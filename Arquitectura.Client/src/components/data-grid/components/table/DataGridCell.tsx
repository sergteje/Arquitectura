import { createElement } from 'react'
import { TableCell } from '@/components/ui/table'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'
import { formatTextValue } from '../../utils/format'
import { getCellValue } from '../../utils/values'
import { useGridTableInstance } from './GridTableContext'

export interface DataGridCellProps {
  rowId: string
  columnId: string
  className?: string
}

export function DataGridCell({ rowId, columnId, className }: DataGridCellProps) {
  const grid = useDataGridContext()
  const table = useGridTableInstance()
  const row = table.getRowModel().rows.find((candidate) => candidate.id === rowId)
  if (!row) {
    return null
  }

  const definition = grid.definition?.columns.find((column) => column.key === columnId)
  const value = getCellValue(row.original, columnId)
  const alignmentClass =
    definition?.alignment === 'right'
      ? 'text-right'
      : definition?.alignment === 'center'
        ? 'text-center'
        : 'text-left'

  if (!definition) {
    return (
      <TableCell className={cn(alignmentClass, className)}>
        {formatTextValue(value)}
      </TableCell>
    )
  }

  const renderer = grid.renderers.resolve(definition.renderer, definition.key)
  const width = grid.visual.columnSizing[definition.key] ?? definition.width ?? undefined

  return (
    <TableCell
      className={cn(alignmentClass, className)}
      style={width ? { width: `${width}px` } : undefined}
      data-column-key={definition.key}
    >
      {createElement(renderer, {
        value,
        row: row.original,
        column: definition,
        context: { tableKey: grid.definition?.tableKey },
      })}
    </TableCell>
  )
}
