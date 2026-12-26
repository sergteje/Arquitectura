import { t } from '@/lib/uiText'
import type { ReactNode } from 'react'
import { AlertTriangle, Inbox, RefreshCw } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'

export interface DataGridLoadingStateProps {
  rows?: number
  columns?: number
  className?: string
}

export function DataGridLoadingState({
  rows = 5,
  columns = 4,
  className,
}: DataGridLoadingStateProps) {
  return (
    <div
      role="status"
      aria-label={t('grid.loading')}
      className={cn('space-y-3 rounded-md border border-border bg-card p-4', className)}
    >
      <div className="flex gap-4">
        {Array.from({ length: Math.max(1, columns) }).map((_, index) => (
          <Skeleton key={index} className="h-4 flex-1" />
        ))}
      </div>
      {Array.from({ length: Math.max(1, rows) }).map((_, rowIndex) => (
        <div key={rowIndex} className="flex gap-4">
          {Array.from({ length: Math.max(1, columns) }).map((_, columnIndex) => (
            <Skeleton key={columnIndex} className="h-8 flex-1" />
          ))}
        </div>
      ))}
    </div>
  )
}

export interface DataGridEmptyStateProps {
  title?: string
  description?: string
  action?: ReactNode
  className?: string
}

export function DataGridEmptyState({
  title = t('grid.empty'),
  description = t('grid.adjustFilters'),
  action,
  className,
}: DataGridEmptyStateProps) {
  return (
    <div
      role="status"
      className={cn(
        'flex flex-col items-center justify-center gap-2 rounded-md border border-dashed border-border bg-card px-6 py-12 text-center',
        className,
      )}
    >
      <Inbox className="h-8 w-8 text-muted-foreground" aria-hidden="true" />
      <p className="text-base font-medium">{title}</p>
      <p className="text-sm text-muted-foreground">{description}</p>
      {action}
    </div>
  )
}

export interface DataGridErrorStateProps {
  error?: Error | null
  title?: string
  onRetry?: () => void
  className?: string
}

export function DataGridErrorState({
  error,
  title = t('grid.loadError'),
  onRetry,
  className,
}: DataGridErrorStateProps) {
  const grid = useDataGridContext()
  const message = error?.message ?? grid.error?.message ?? t('common.error')
  const retry = onRetry ?? grid.refetch

  return (
    <div
      role="alert"
      className={cn(
        'flex flex-col items-center justify-center gap-2 rounded-md border border-red-500/40 bg-red-500/5 px-6 py-10 text-center',
        className,
      )}
    >
      <AlertTriangle className="h-8 w-8 text-red-600 dark:text-red-400" aria-hidden="true" />
      <p className="text-base font-medium text-red-700 dark:text-red-300">{title}</p>
      <p className="text-sm text-muted-foreground">{message}</p>
      <Button type="button" variant="outline" size="sm" onClick={retry}>
        <RefreshCw className="mr-2 h-4 w-4" aria-hidden="true" />{t('common.retry')}
      </Button>
    </div>
  )
}
