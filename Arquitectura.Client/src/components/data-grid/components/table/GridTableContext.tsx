import { createContext, useContext } from 'react'
import type { ReactTable } from '@tanstack/react-table'
import type { GridTableFeatures } from '../../engine/gridFeatures'
import type { GridRow } from '../../types/grid'

export type GridTableInstance = ReactTable<GridTableFeatures, GridRow>

export const GridTableContext = createContext<GridTableInstance | null>(null)

export function useGridTableInstance(): GridTableInstance {
  const table = useContext(GridTableContext)
  if (!table) {
    throw new Error('Grid table components must be used within DataGridTable')
  }

  return table
}
