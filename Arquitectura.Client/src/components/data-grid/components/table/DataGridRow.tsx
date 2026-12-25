import type { ReactNode } from 'react'
import { TableCell, TableRow } from '@/components/ui/table'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'
import { DataGridCell } from './DataGridCell'
import { getGroupLevel } from './groupRows'
import { useGridTableInstance } from './GridTableContext'
import { SelectionCheckbox } from '../selection/SelectionCheckbox'

export interface DataGridRowProps {
  rowId: string
  showSelection?: boolean
  rowActions?: (row: Record<string, unknown>) => ReactNode
  actionsLabel?: string
  className?: string
  virtualIndex?: number
  measureElement?: (element: HTMLTableRowElement | null) => void
}

export function DataGridRow({
  rowId,
  showSelection = false,
  rowActions,
  actionsLabel = 'Actions',
  className,
  virtualIndex,
  measureElement,
}: DataGridRowProps) {
  const grid = useDataGridContext()
  const table = useGridTableInstance()
  const row = table.getRowModel().rowsById[rowId]
  if (!row) {
    return null
  }

  const selected = grid.selection.rowSelection[rowId] === true
  const visibleColumns = table.getVisibleLeafColumns()
  const isGroupRow = row.original.__count !== undefined
  const isDetailRow = row.original.__detail === true
  const densityClass =
    grid.visual.density === 'compact'
      ? '[&>td]:py-1'
      : grid.visual.density === 'spacious'
        ? '[&>td]:py-4'
        : '[&>td]:py-2.5'

  return (
    <TableRow
      ref={measureElement}
      data-index={virtualIndex}
      data-state={selected ? 'selected' : undefined}
      data-density={grid.visual.density}
      data-group-row={isGroupRow ? 'true' : undefined}
      data-group-level={isGroupRow ? getGroupLevel(row.original) : undefined}
      data-detail-row={isDetailRow ? 'true' : undefined}
      className={cn(densityClass, isGroupRow && 'bg-muted/40 font-medium', className)}
    >
      {showSelection && (
        <TableCell className="w-10">
          {row.depth === 0 && (
            <SelectionCheckbox
              checked={selected}
              onCheckedChange={(checked) => grid.setRowSelected(rowId, checked)}
              ariaLabel={`Select row ${rowId}`}
            />
          )}
        </TableCell>
      )}
      {visibleColumns.map((column) => (
        <DataGridCell key={column.id} rowId={rowId} columnId={column.id} />
      ))}
      {rowActions && (
        <TableCell className="text-right" aria-label={actionsLabel}>
          {rowActions(row.original)}
        </TableCell>
      )}
    </TableRow>
  )
}
