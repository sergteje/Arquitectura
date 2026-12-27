import { useUiLocale, t } from '@/lib/uiText'
import type { ReactNode } from 'react'
import { TableCell, TableRow } from '@/components/ui/table'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'
import { DataGridCell } from './DataGridCell'
import { getGroupLevel } from './groupRows'
import { useGridTableInstance } from './GridTableContext'
import { gridAuxiliaryPin, gridVisibleColumns } from './columnPinLayout'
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
  actionsLabel = t('grid.actions'),
  className,
  virtualIndex,
  measureElement,
}: DataGridRowProps) {
  useUiLocale()
  const grid = useDataGridContext()
  const table = useGridTableInstance()
  const row = table.getRowModel().rowsById[rowId]
  if (!row) {
    return null
  }

  const selected = grid.allMatchingSelected || grid.selection.rowSelection[rowId] === true
  const visibleColumns = gridVisibleColumns(table)
  const selectionPin = gridAuxiliaryPin(table, 'start')
  const actionsPin = gridAuxiliaryPin(table, 'end')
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
      data-grid-row-id={rowId}
      data-state={selected ? 'selected' : undefined}
      data-density={grid.visual.density}
      data-group-row={isGroupRow ? 'true' : undefined}
      data-group-level={isGroupRow ? getGroupLevel(row.original) : undefined}
      data-detail-row={isDetailRow ? 'true' : undefined}
      className={cn(densityClass, 'group/row hover:bg-accent data-[state=selected]:bg-accent data-[state=selected]:text-accent-foreground', isGroupRow && 'border-t-2 border-border bg-muted font-semibold', className)}
    >
      {showSelection && (
        <TableCell {...selectionPin?.attributes} style={selectionPin?.style} className={cn("w-10 p-0!", selectionPin?.className)}>
          {row.depth === 0 && (
            <SelectionCheckbox
              checked={selected}
              disabled={grid.allMatchingSelected || grid.isFetching}
              onCheckedChange={(checked) => grid.setRowSelected(rowId, checked)}
              ariaLabel={t('grid.selectRow', { id: rowId })}
            />
          )}
        </TableCell>
      )}
      {visibleColumns.map((column) => (
        <DataGridCell key={column.id} rowId={rowId} columnId={column.id} />
      ))}
      {rowActions && (
        <TableCell {...actionsPin?.attributes} style={actionsPin?.style} className={cn("text-right", actionsPin?.className)} aria-label={actionsLabel}>
          {rowActions(row.original)}
        </TableCell>
      )}
    </TableRow>
  )
}
