import { useUiLocale, t } from '@/lib/uiText'
import type { ReactNode } from 'react'
import { cn } from '@/lib/utils'
import type { GridQueryRequest } from '../../types/grid'
import { useDataGridContext } from '../../core/DataGridContext'

export type DataGridBulkSelection =
  | { scope: 'rows'; rowIds: string[]; count: number }
  | { scope: 'allMatching'; rowIds: []; count: number; query: GridQueryRequest }

export interface DataGridBulkActionsProps {
  children?: ReactNode | ((selection: DataGridBulkSelection) => ReactNode)
  className?: string
}

export function DataGridBulkActions({ children, className }: DataGridBulkActionsProps) {
  useUiLocale()
  const grid = useDataGridContext()
  if (!grid.definition?.capabilities.selection || grid.selectedRowCount === 0) {
    return null
  }

  if (grid.isFetching || grid.query.search.trim() !== (grid.queryRequest.search ?? '')) return null
  const selection: DataGridBulkSelection = grid.allMatchingSelected
    ? { scope: 'allMatching', rowIds: [], count: grid.selectedRowCount,
        query: structuredClone({ ...grid.queryRequest, page: 1 }) }
    : { scope: 'rows', rowIds: grid.selectedRowIds, count: grid.selectedRowCount }
  const content = typeof children === 'function' ? children(selection) : children

  return (
    <div
      role="region"
      aria-label={t('grid.bulkActions')}
      className={cn('inline-flex min-w-0 max-w-full flex-wrap items-center gap-2', className)}
    >
      {content}
    </div>
  )
}
