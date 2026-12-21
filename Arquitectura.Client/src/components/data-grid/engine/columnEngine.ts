import { createColumnHelper, type ColumnDef } from '@tanstack/react-table'
import type { GridColumnDefinition, GridDefinition, GridRow } from '../types/grid'
import { formatTextValue } from '../utils/format'
import { getCellValue } from '../utils/values'
import type { GridTableFeatures } from './gridFeatures'

/**
 * Converts the backend definition into ordered engine columns. The backend definition is the only
 * source of columns; no client column is ever added.
 */
export function createEngineColumns(definition: GridDefinition): GridColumnDefinition[] {
  return [...definition.columns].sort((left, right) => left.order - right.order)
}

export function createEngineColumnMap(
  columns: readonly GridColumnDefinition[],
): Map<string, GridColumnDefinition> {
  return new Map(columns.map((column) => [column.key, column]))
}

export function createTanStackColumns<TData extends GridRow = GridRow>(
  definition: GridDefinition,
  columns: readonly GridColumnDefinition[] = createEngineColumns(definition),
): ColumnDef<GridTableFeatures, TData>[] {
  const columnHelper = createColumnHelper<GridTableFeatures, TData>()

  return columns.map((column) =>
    columnHelper.accessor((row) => getCellValue(row, column.key), {
      id: column.key,
      header: column.title,
      cell: (info) => formatTextValue(info.getValue()),
      enableSorting: column.sortable,
      enableColumnFilter: column.filterable,
      enableHiding: !column.alwaysVisible,
      enableResizing: column.resizable,
      enablePinning: column.pinnable,
      size: column.width ?? undefined,
      minSize: column.minWidth ?? undefined,
      maxSize: column.maxWidth ?? undefined,
    }),
  )
}
