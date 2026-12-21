import type { ReactNode } from 'react'
import type { GridRow } from '../types/grid'
import { DataGridContext } from './DataGridContext'
import type { UseDataGridResult } from './useDataGrid'

export interface DataGridProviderProps<TData extends GridRow = GridRow> {
  value: UseDataGridResult<TData>
  children: ReactNode
}

export function DataGridProvider<TData extends GridRow = GridRow>({
  value,
  children,
}: DataGridProviderProps<TData>) {
  return (
    <DataGridContext.Provider value={value as unknown as UseDataGridResult<GridRow>}>
      {children}
    </DataGridContext.Provider>
  )
}
