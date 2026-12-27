import { useUiLocale, t } from '@/lib/uiText'
import { localizedError, technicalErrorDetail } from '@/lib/problem'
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
  useUiLocale()
  return (
    <div
      role="status"
      aria-label={t('grid.loading')}
      className={cn('space-y-3 rounded-lg border border-border bg-card p-4', className)}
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
  useUiLocale()
  return (
    <div
      role="status"
      className={cn(
        'flex flex-col items-center justify-center gap-2 rounded-lg border border-dashed border-border bg-card px-6 py-12 text-center',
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
  useUiLocale()
  const grid = useDataGridContext()
  const failure = error ?? grid.error
  const message = localizedError(failure, t('common.error'))
  const detail = technicalErrorDetail(failure)
  const retry = onRetry ?? grid.refetch

  return (
    <div
      role="alert"
      className={cn(
        'flex flex-col items-center justify-center gap-2 rounded-lg border border-border bg-destructive-muted px-6 py-10 text-center',
        className,
      )}
    >
      <AlertTriangle className="h-8 w-8 text-destructive" aria-hidden="true" />
      <p className="text-base font-medium text-destructive">{title}</p>
      <p className="text-sm text-muted-foreground">{message}</p>
      {detail && detail !== message && <details className="max-w-full wrap-anywhere text-sm text-muted-foreground">
        <summary>{t('common.technicalDetail')}</summary><span>{detail}</span>
      </details>}
      <Button type="button" variant="outline" size="sm" onClick={retry}>
        <RefreshCw className="mr-2 h-4 w-4" aria-hidden="true" />{t('common.retry')}
      </Button>
    </div>
  )
}
