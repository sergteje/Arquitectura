import { useUiLocale, t } from '@/lib/uiText'
import type { ReactNode } from 'react'
import { TableCell, TableFooter, TableRow } from '@/components/ui/table'
import { useDataGridContext } from '../../core/DataGridContext'
import { useGridTableInstance } from './GridTableContext'

export interface DataGridFooterProps {
  children?: ReactNode
  showSelection?: boolean
  showActions?: boolean
  className?: string
}

export function DataGridFooter({
  children,
  showSelection = false,
  showActions = false,
  className,
}: DataGridFooterProps) {
  useUiLocale()
  const grid = useDataGridContext()
  const table = useGridTableInstance()

  if (!children) {
    return null
  }

  const visibleColumns = table.getVisibleLeafColumns()
  const columnCount = visibleColumns.length + (showSelection ? 1 : 0) + (showActions ? 1 : 0)

  return (
    <TableFooter className={className}>
      <TableRow>
        <TableCell colSpan={Math.max(columnCount, 1)}>
          {children}
          {grid.data ? (
            <span className="sr-only">{t('grid.totalRows', { count: grid.data.totalCount })}</span>
          ) : null}
        </TableCell>
      </TableRow>
    </TableFooter>
  )
}
