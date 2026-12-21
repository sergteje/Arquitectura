import type { ReactNode } from 'react'
import { TableBody } from '@/components/ui/table'
import { useGridTableInstance } from './GridTableContext'
import { DataGridRow } from './DataGridRow'

export interface DataGridBodyProps {
  showSelection?: boolean
  rowActions?: (row: Record<string, unknown>) => ReactNode
  actionsLabel?: string
  className?: string
}

export function DataGridBody({
  showSelection = false,
  rowActions,
  actionsLabel,
  className,
}: DataGridBodyProps) {
  const table = useGridTableInstance()
  const rows = table.getRowModel().rows

  return (
    <TableBody className={className}>
      {rows.map((row) => (
        <DataGridRow
          key={row.id}
          rowId={row.id}
          showSelection={showSelection}
          rowActions={rowActions}
          actionsLabel={actionsLabel}
        />
      ))}
    </TableBody>
  )
}
