import type { ReactNode } from 'react'
import { cn } from '@/lib/utils'
import { DataGridFilters } from '../filters'
import { DataGridPagination } from '../pagination'
import { DataGridTable } from '../table'
import { DataGridToolbar } from '../toolbar'

export interface DataGridLayoutProps {
  className?: string
  rowActions?: (row: Record<string, unknown>) => ReactNode
  actionsLabel?: string
  toolbarChildren?: ReactNode
  showToolbar?: boolean
  showFilters?: boolean
  showPagination?: boolean
  footer?: ReactNode
  emptyTitle?: string
  emptyDescription?: string
  emptyAction?: ReactNode
}

export function DataGridLayout({
  className,
  rowActions,
  actionsLabel,
  toolbarChildren,
  showToolbar = true,
  showFilters = true,
  showPagination = true,
  footer,
  emptyTitle,
  emptyDescription,
  emptyAction,
}: DataGridLayoutProps) {
  return (
    <div className={cn('space-y-3', className)}>
      {showToolbar && <DataGridToolbar>{toolbarChildren}</DataGridToolbar>}
      {showFilters && <DataGridFilters />}
      <DataGridTable
        rowActions={rowActions}
        actionsLabel={actionsLabel}
        footer={footer}
        emptyTitle={emptyTitle}
        emptyDescription={emptyDescription}
        emptyAction={emptyAction}
      />
      {showPagination && <DataGridPagination />}
    </div>
  )
}
