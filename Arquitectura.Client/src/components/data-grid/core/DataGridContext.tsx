import { createContext, useContext } from 'react'
import type { GridRow } from '../types/grid'
import type { UseDataGridResult } from './useDataGrid'

export const DataGridContext = createContext<UseDataGridResult<GridRow> | null>(null)

export function useDataGridContext<TData extends GridRow = GridRow>(): UseDataGridResult<TData> {
  const context = useContext(DataGridContext)
  if (!context) {
    throw new Error('useDataGridContext must be used within a DataGridProvider')
  }

  return context as unknown as UseDataGridResult<TData>
}
