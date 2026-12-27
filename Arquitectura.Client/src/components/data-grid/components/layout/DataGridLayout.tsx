import type { ReactNode } from 'react'
import { cn } from '@/lib/utils'
import { DataGridFilters } from '../filters'
import { DataGridPagination } from '../pagination'
import type { DataGridBulkSelection } from '../selection'
import { DataGridTable } from '../table'
import { DataGridToolbar } from '../toolbar'

export interface DataGridLayoutProps {
  className?: string
  onRowActivate?: (row: Record<string, unknown>) => void
  rowActions?: (row: Record<string, unknown>) => ReactNode
  actionsLabel?: string
  toolbarChildren?: ReactNode
  showToolbar?: boolean
  showFilters?: boolean
  showPagination?: boolean
  showViews?: boolean
  showExport?: boolean
  bulkActions?: ReactNode | ((selection: DataGridBulkSelection) => ReactNode)
  footer?: ReactNode
  emptyTitle?: string
  emptyDescription?: string
  emptyAction?: ReactNode
  virtualizeThreshold?: number
}

export function DataGridLayout({
  className,
  onRowActivate,
  rowActions,
  actionsLabel,
  toolbarChildren,
  showToolbar = true,
  showFilters = true,
  showPagination = true,
  showViews,
  showExport,
  bulkActions,
  footer,
  emptyTitle,
  emptyDescription,
  emptyAction,
  virtualizeThreshold,
}: DataGridLayoutProps) {
  return (
    <div className={cn('min-w-0 space-y-3', className)}>
      {showToolbar && (
        <DataGridToolbar
          showViews={showViews}
          showExport={showExport}
          bulkActions={bulkActions}
        >
          {toolbarChildren}
        </DataGridToolbar>
      )}
      {showFilters && <DataGridFilters />}
      <DataGridTable
        onRowActivate={onRowActivate}
        rowActions={rowActions}
        actionsLabel={actionsLabel}
        footer={footer}
        emptyTitle={emptyTitle}
        emptyDescription={emptyDescription}
        emptyAction={emptyAction}
        virtualizeThreshold={virtualizeThreshold}
      />
      {showPagination && <DataGridPagination />}
    </div>
  )
}
