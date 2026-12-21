import type { ReactNode } from 'react'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'

export interface DataGridBulkSelection {
  rowIds: string[]
  count: number
}

export interface DataGridBulkActionsProps {
  children?: ReactNode | ((selection: DataGridBulkSelection) => ReactNode)
  className?: string
}

export function DataGridBulkActions({ children, className }: DataGridBulkActionsProps) {
  const grid = useDataGridContext()
  if (!grid.definition?.capabilities.selection || grid.selectedRowCount === 0) {
    return null
  }

  const selection: DataGridBulkSelection = {
    rowIds: grid.selectedRowIds,
    count: grid.selectedRowCount,
  }
  const content = typeof children === 'function' ? children(selection) : children

  return (
    <div
      role="region"
      aria-label="Bulk actions"
      className={cn('inline-flex items-center gap-2', className)}
    >
      {content}
    </div>
  )
}
