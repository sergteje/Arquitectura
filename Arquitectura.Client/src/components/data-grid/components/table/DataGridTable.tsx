import { useRef, type ReactNode } from 'react'
import { Table } from '@/components/ui/table'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'
import { useGridTableEngine } from '../../engine'
import { DataGridEmptyState, DataGridErrorState, DataGridLoadingState } from '../states'
import { DataGridBody } from './DataGridBody'
import { DataGridFooter } from './DataGridFooter'
import { DataGridHeader } from './DataGridHeader'
import { GridTableContext, type GridTableInstance } from './GridTableContext'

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
  const getChildRows = grid.query.groupBy ? undefined : grid.getChildRows
  const table = useGridTableEngine({
    definition: grid.definition,
    data: grid.data,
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

  const showSelection = Boolean(grid.definition?.capabilities.selection) && !grid.query.groupBy
  const showActions = Boolean(rowActions) && !grid.query.groupBy
  const virtualize =
    virtualizeThreshold !== undefined &&
    (getChildRows ? table.getRowModel().rows.length : grid.data.items.length) >= virtualizeThreshold

  return (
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
  )
}
