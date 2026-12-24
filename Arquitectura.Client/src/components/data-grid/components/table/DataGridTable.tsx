import { useMemo, useRef, useState, type ReactNode } from 'react'
import { Table } from '@/components/ui/table'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'
import { useGridTableEngine } from '../../engine'
import { DataGridEmptyState, DataGridErrorState, DataGridLoadingState } from '../states'
import { DataGridBody } from './DataGridBody'
import { DataGridFooter } from './DataGridFooter'
import { DataGridHeader } from './DataGridHeader'
import { GridGroupContext } from './GridGroupContext'
import { GridTableContext, type GridTableInstance } from './GridTableContext'
import { expandableGroupKeys, filterVisibleGroupRows } from './groupRows'

const EMPTY_GROUP_SET = new Set<string>()

export interface DataGridTableProps {
  className?: string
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
  rowActions,
  actionsLabel = 'Actions',
  emptyTitle,
  emptyDescription,
  emptyAction,
  footer,
  virtualizeThreshold,
  virtualRowHeight = 44,
}: DataGridTableProps) {
  const grid = useDataGridContext()
  const scrollRef = useRef<HTMLDivElement>(null)
  const groupBy = grid.query.groupBy
  const groupScope = `${grid.query.page}:${groupBy.join('|')}`
  const [collapsedByScope, setCollapsedByScope] = useState<Record<string, Set<string>>>({})
  const collapsedGroups = collapsedByScope[groupScope] ?? EMPTY_GROUP_SET
  const getChildRows = groupBy.length > 0 ? undefined : grid.getChildRows

  const items = grid.data?.items
  const visibleItems = useMemo(
    () => (items ? filterVisibleGroupRows(items, groupBy, collapsedGroups) : []),
    [items, groupBy, collapsedGroups],
  )
  const expandableKeys = useMemo(
    () => (items ? expandableGroupKeys(items, groupBy) : new Set<string>()),
    [items, groupBy],
  )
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
    }),
    [collapsedGroups, expandableKeys, groupScope],
  )
  const table = useGridTableEngine({
    definition: grid.definition,
    data: tableData,
    query: grid.query,
    visual: grid.visual,
    selection: grid.selection,
    rowIdResolver: grid.getRowId,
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

  const showSelection = Boolean(grid.definition?.capabilities.selection) && grid.query.groupBy.length === 0
  const showActions = Boolean(rowActions) && grid.query.groupBy.length === 0
  const virtualize =
    virtualizeThreshold !== undefined &&
    (getChildRows ? table.getRowModel().rows.length : visibleItems.length) >= virtualizeThreshold

  return (
    <GridGroupContext.Provider value={groupContext}>
      <GridTableContext.Provider value={table as unknown as GridTableInstance}>
        <div
          className={cn('rounded-md border border-border bg-card text-card-foreground', className)}
          data-density={grid.visual.density}
        >
          <div ref={scrollRef} className={cn(virtualize && 'max-h-[480px] overflow-auto')}>
            <Table>
              <DataGridHeader
                showSelection={showSelection}
                showActions={showActions}
                actionsLabel={actionsLabel}
              />
              <DataGridBody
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
            </Table>
          </div>
        </div>
      </GridTableContext.Provider>
    </GridGroupContext.Provider>
  )
}
