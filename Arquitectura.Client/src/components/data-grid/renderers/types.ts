import type { ComponentType } from 'react'
import type { GridColumnDefinition, GridRow } from '../types/grid'

export interface GridRendererProps<TValue = unknown, TData extends GridRow = GridRow> {
  value: TValue
  row: TData
  column: GridColumnDefinition
  context?: unknown
}

export type GridRenderer = ComponentType<GridRendererProps>
