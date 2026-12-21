import type { ReactNode } from 'react'
import { DataGridLayout } from '../components/layout/DataGridLayout'
import type { GridRow } from '../types/grid'
import { DataGridProvider } from './DataGridProvider'
import { useDataGrid, type UseDataGridOptions } from './useDataGrid'

export interface DataGridProps<TData extends GridRow = GridRow>
  extends UseDataGridOptions<TData> {
  children?: ReactNode
  className?: string
  rowActions?: (row: TData) => ReactNode
  actionsLabel?: string
  showToolbar?: boolean
  showFilters?: boolean
  showPagination?: boolean
  footer?: ReactNode
  emptyTitle?: string
  emptyDescription?: string
  emptyAction?: ReactNode
}

export function DataGrid<TData extends GridRow = GridRow>({
  children,
  className,
  rowActions,
  actionsLabel,
  showToolbar,
  showFilters,
  showPagination,
  footer,
  emptyTitle,
  emptyDescription,
  emptyAction,
  ...options
}: DataGridProps<TData>) {
  const grid = useDataGrid<TData>(options)

  return (
    <DataGridProvider value={grid}>
      <div className={className} data-data-grid={grid.definition?.tableKey ?? undefined}>
        {children ?? (
          <DataGridLayout
            rowActions={rowActions as ((row: Record<string, unknown>) => ReactNode) | undefined}
            actionsLabel={actionsLabel}
            showToolbar={showToolbar}
            showFilters={showFilters}
            showPagination={showPagination}
            footer={footer}
            emptyTitle={emptyTitle}
            emptyDescription={emptyDescription}
            emptyAction={emptyAction}
          />
        )}
      </div>
    </DataGridProvider>
  )
}
