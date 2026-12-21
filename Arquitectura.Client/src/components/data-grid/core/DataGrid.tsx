import type { ReactNode } from 'react'
import type { GridRow } from '../types/grid'
import { DataGridProvider } from './DataGridProvider'
import { useDataGrid, type UseDataGridOptions } from './useDataGrid'

export interface DataGridProps<TData extends GridRow = GridRow>
  extends UseDataGridOptions<TData> {
  children?: ReactNode
  className?: string
}

export function DataGrid<TData extends GridRow = GridRow>({
  children,
  className,
  ...options
}: DataGridProps<TData>) {
  const grid = useDataGrid<TData>(options)

  return (
    <DataGridProvider value={grid}>
      <div className={className} data-data-grid={grid.definition?.tableKey ?? undefined}>
        {children}
      </div>
    </DataGridProvider>
  )
}
