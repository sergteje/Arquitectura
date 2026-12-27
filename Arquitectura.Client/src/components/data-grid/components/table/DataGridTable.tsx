import { useUiLocale, t } from '@/lib/uiText'
import { useMemo, useRef, useState, type ReactNode } from 'react'
import { useQueries } from '@tanstack/react-query'
import { cn } from '@/lib/utils'
import { gridQueryKeys, scopeGridKey } from '../../adapters/query/gridQueryKeys'
import { useDataGridContext } from '../../core/DataGridContext'
import { useGridTableEngine } from '../../engine'
import { useGridAdapter } from '../../hooks/gridHookOptions'
import type { GridQueryRequest, GridRow } from '../../types/grid'
import { DataGridEmptyState, DataGridErrorState, DataGridLoadingState } from '../states'
import { DataGridBody } from './DataGridBody'
import { DataGridFooter } from './DataGridFooter'
import { DataGridHeader } from './DataGridHeader'
import { gridVisibleColumns, useGridPinLayout } from './columnPinLayout'
import { GridGroupContext } from './GridGroupContext'
import { GridTableContext, type GridTableInstance } from './GridTableContext'
import {
  MAX_GROUP_DETAIL_ROWS,
  buildGroupDetailRequest,
  expandableGroupKeys,
  filterVisibleGroupRows,
  getGroupLevel,
  getGroupRowKey,
} from './groupRows'

const EMPTY_GROUP_SET = new Set<string>()

interface GroupDetailResult {
  items: GridRow[]
  totalCount: number
}

async function loadGroupDetailRows(
  adapter: ReturnType<typeof useGridAdapter>,
  tableKey: string,
  request: GridQueryRequest,
  signal: AbortSignal,
): Promise<GroupDetailResult> {
  const items: GridRow[] = []
  let page = 1
  let totalPages = 1
  let totalCount = 0
  while (page <= totalPages && items.length < MAX_GROUP_DETAIL_ROWS) {
    const response = await adapter.getData<GridRow>(tableKey, { ...request, page }, { signal })
    if (page === 1) {
      totalPages = response.totalPages
      totalCount = response.totalCount
    }
    items.push(...response.items)
    if (response.items.length === 0) break
    page += 1
  }
  return {
    items: items.slice(0, MAX_GROUP_DETAIL_ROWS),
    totalCount: Math.max(totalCount, items.length),
  }
}

export interface DataGridTableProps {
  className?: string
  onRowActivate?: (row: Record<string, unknown>) => void
  rowActions?: (row: Record<string, unknown>) => ReactNode
  actionsLabel?: string
  emptyTitle?: string
  emptyDescription?: string
  emptyAction?: ReactNode
  footer?: ReactNode
  virtualizeThreshold?: number
  virtualRowHeight?: number
}

export function DataGridTable({
  className,
  onRowActivate,
  rowActions,
  actionsLabel = t('grid.actions'),
  emptyTitle,
  emptyDescription,
  emptyAction,
  footer,
  virtualizeThreshold = 200,
  virtualRowHeight = 44,
}: DataGridTableProps) {
  useUiLocale()
  const grid = useDataGridContext()
  const scrollRef = useRef<HTMLDivElement>(null)
  const groupBy = grid.query.groupBy
  const groupScope = JSON.stringify([grid.tableKey, grid.queryRequest])
  const [collapsedByScope, setCollapsedByScope] = useState<Record<string, Set<string>>>({})
  const [expandedLeafByScope, setExpandedLeafByScope] = useState<Record<string, Set<string>>>({})
  const collapsedGroups = collapsedByScope[groupScope] ?? EMPTY_GROUP_SET
  const expandedLeaves = expandedLeafByScope[groupScope] ?? EMPTY_GROUP_SET
  const getChildRows = groupBy.length > 0 ? undefined : grid.getChildRows

  const items = grid.data?.items
  const expandableKeys = useMemo(
    () => (items ? expandableGroupKeys(items, groupBy) : new Set<string>()),
    [items, groupBy],
  )
  const leafGroups = useMemo(() => {
    const map = new Map<string, GridRow>()
    if (!items || groupBy.length === 0) return map
    for (const row of items) {
      if (row.__count === undefined) continue
      const key = getGroupRowKey(row, groupBy)
      if (!expandableKeys.has(key)) map.set(key, row)
    }
    return map
  }, [items, groupBy, expandableKeys])
  const requestedLeaves = useMemo(
    () =>
      Array.from(expandedLeaves)
        .filter((key) => leafGroups.has(key))
        .map((key) => ({ key, row: leafGroups.get(key)! })),
    [expandedLeaves, leafGroups],
  )
  const detailPageSize = Math.max(1, Math.min(grid.definition?.maxPageSize ?? 100, 100))
  const detailRequests = useMemo(
    () =>
      requestedLeaves.map(({ row }) =>
        buildGroupDetailRequest(
          grid.queryRequest,
          groupBy,
          row,
          detailPageSize,
        ),
      ),
    [requestedLeaves, grid.queryRequest, groupBy, detailPageSize],
  )
  const adapter = useGridAdapter({ adapter: grid.adapter })
  const tableKey = grid.tableKey ?? ''
  const detailState = useQueries({
    queries: detailRequests.map((request) => ({
      queryKey: scopeGridKey(adapter.organizationScope, gridQueryKeys.groupDetails(tableKey, request)),
      queryFn: ({ signal }: { signal: AbortSignal }) =>
        loadGroupDetailRows(adapter, tableKey, request, signal),
      enabled: tableKey.trim() !== '',
      staleTime: 30_000,
    })),
    combine: (results) => {
      const rowsByKey = new Map<string, GridRow[]>()
      const loadingKeys = new Set<string>()
      results.forEach((result, index) => {
        const leaf = requestedLeaves[index]
        if (!leaf) return
        if (result.isPending && tableKey.trim() !== '') loadingKeys.add(leaf.key)
        const detailLevel = getGroupLevel(leaf.row)
        const mapped: GridRow[] = (result.data?.items ?? []).map((item, itemIndex) => ({
          ...item,
          __detail: true,
          __detailParent: leaf.key,
          __detailLevel: detailLevel,
          __detailRowKey: `${leaf.key}:${itemIndex}`,
        }))
        const notice = tableKey.trim() === ''
          ? t('grid.detailsRequireTable')
          : result.isError
            ? t('grid.detailsFailed')
            : result.data?.items.length === 0
              ? t('grid.detailsEmpty')
              : result.data && result.data.totalCount > result.data.items.length
                ? t('grid.showFirstRows', { shown: result.data.items.length, total: result.data.totalCount })
                : null
        if (notice) {
          mapped.push({
            __detail: true,
            __detailParent: leaf.key,
            __detailLevel: detailLevel,
            __detailRowKey: `${leaf.key}:notice`,
            __detailNotice: notice,
            __detailError: tableKey.trim() === '' || result.isError,
          })
        }
        rowsByKey.set(leaf.key, mapped)
      })
      return { rowsByKey, loadingKeys }
    },
  })
  const visibleItems = useMemo(() => {
    if (!items) return []
    const base = filterVisibleGroupRows(items, groupBy, collapsedGroups)
    if (groupBy.length === 0) return base
    const result: GridRow[] = []
    for (const row of base) {
      result.push(row)
      if (row.__count === undefined) continue
      const key = getGroupRowKey(row, groupBy)
      const details = detailState.rowsByKey.get(key)
      if (details && details.length > 0) result.push(...details)
    }
    return result
  }, [items, groupBy, collapsedGroups, detailState.rowsByKey])
  const tableData = useMemo(
    () => (grid.data ? { ...grid.data, items: visibleItems } : null),
    [grid.data, visibleItems],
  )
  const groupContext = useMemo(
    () => ({
      isCollapsed: (key: string) => collapsedGroups.has(key),
      toggle: (key: string) =>
        setCollapsedByScope((previous) => {
          const current = previous[groupScope] ?? EMPTY_GROUP_SET
          const next = new Set(current)
          if (next.has(key)) {
            next.delete(key)
          } else {
            next.add(key)
          }
          return { ...previous, [groupScope]: next }
        }),
      hasChildren: (key: string) => expandableKeys.has(key),
      isLeafExpanded: (key: string) => expandedLeaves.has(key),
      toggleLeaf: (key: string) =>
        setExpandedLeafByScope((previous) => {
          const current = previous[groupScope] ?? EMPTY_GROUP_SET
          const next = new Set(current)
          if (next.has(key)) {
            next.delete(key)
          } else {
            next.add(key)
          }
          return { ...previous, [groupScope]: next }
        }),
      isLeafLoading: (key: string) => detailState.loadingKeys.has(key),
    }),
    [collapsedGroups, expandableKeys, expandedLeaves, detailState.loadingKeys, groupScope],
  )
  const table = useGridTableEngine({
    definition: grid.definition,
    data: tableData,
    query: grid.query,
    visual: grid.visual,
    selection: grid.selection,
    rowIdResolver: (row, index) => {
      if (row.__detail === true && typeof row.__detailParent === 'string') {
        return `detail:${row.__detailParent}:${String(row.__detailRowKey ?? index)}`
      }
      if (groupBy.length > 0 && row.__count !== undefined) {
        return `group:${getGroupRowKey(row, groupBy)}`
      }
      return grid.getRowId(row, index)
    },
    getChildRows,
    onSortingChange: grid.setSorting,
    onPaginationChange: (pagination) => {
      if (pagination.pageSize !== grid.query.pageSize) {
        grid.setPageSize(pagination.pageSize)
      } else {
        grid.setPage(pagination.page)
      }
    },
    onRowSelectionChange: grid.setRowSelectionState,
    onColumnVisibilityChange: (visibility) => {
      for (const [key, visible] of Object.entries(visibility)) {
        if (grid.visual.columnVisibility[key] !== visible) {
          grid.setColumnVisibility(key, visible)
        }
      }
    },
    onColumnOrderChange: grid.setColumnOrder,
  })

  const showSelection = Boolean(grid.definition?.capabilities.selection) && grid.query.groupBy.length === 0
  const showActions = Boolean(rowActions) && grid.query.groupBy.length === 0
  const pinLayoutKey = JSON.stringify([showSelection, showActions,
    gridVisibleColumns(table as unknown as GridTableInstance).map(column => [column.id, column.getIsPinned(), column.getPinnedIndex()])])
  const mounted = !grid.isLoading && !grid.error && Boolean(grid.data?.items.length)
  useGridPinLayout(scrollRef, pinLayoutKey, mounted)

  if (grid.isLoading) {
    return <DataGridLoadingState />
  }

  if (grid.error) {
    return <DataGridErrorState error={grid.error} onRetry={grid.refetch} />
  }

  if (!grid.data || grid.data.items.length === 0) {
    return (
      <DataGridEmptyState
        title={emptyTitle}
        description={emptyDescription}
        action={emptyAction}
      />
    )
  }

  const virtualize =
    (getChildRows ? table.getRowModel().rows.length : visibleItems.length) >= virtualizeThreshold

  return (
    <GridGroupContext.Provider value={groupContext}>
      <GridTableContext.Provider value={table as unknown as GridTableInstance}>
        <div
          className={cn('min-w-0 max-w-full rounded-lg border border-border bg-card text-card-foreground', className)}
          data-density={grid.visual.density}
        >
          <div ref={scrollRef} className="relative max-h-[480px] max-w-full overflow-auto rounded-lg">
            <table className="w-full caption-bottom text-sm">
              <DataGridHeader
                showSelection={showSelection}
                showActions={showActions}
                actionsLabel={actionsLabel}
              />
              <DataGridBody
                onRowActivate={grid.query.groupBy.length === 0 ? onRowActivate : undefined}
                showSelection={showSelection}
                rowActions={showActions ? rowActions : undefined}
                actionsLabel={actionsLabel}
                virtualize={virtualize}
                rowHeight={virtualRowHeight}
                scrollRef={scrollRef}
              />
              <DataGridFooter showSelection={showSelection} showActions={showActions}>
                {footer}
              </DataGridFooter>
            </table>
          </div>
        </div>
      </GridTableContext.Provider>
    </GridGroupContext.Provider>
  )
}
