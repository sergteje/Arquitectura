import { useUiLocale, t } from '@/lib/uiText'
import { ChevronLeft, ChevronRight } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'

export interface DataGridPaginationProps {
  className?: string
  pageSizeOptions?: number[]
}

export function DataGridPagination({
  className,
  pageSizeOptions = [10, 20, 50, 100],
}: DataGridPaginationProps) {
  useUiLocale()
  const grid = useDataGridContext()
  const data = grid.data

  if (!data) {
    return null
  }

  const maxPageSize = grid.definition?.maxPageSize ?? Math.max(...pageSizeOptions)
  const sizes = Array.from(
    new Set([
      ...pageSizeOptions.filter((size) => size <= maxPageSize),
      ...(grid.definition?.defaultPageSize ? [grid.definition.defaultPageSize] : []),
      data.pageSize,
    ]),
  ).sort((left, right) => left - right)
  const totalPages = Math.max(1, data.totalPages)

  return (
    <nav
      aria-label={t('grid.pagination')}
      className={cn('flex min-w-0 flex-wrap items-center justify-between gap-2 rounded-lg border border-border bg-card p-2.5 text-sm', className)}
    >
      <span className="text-muted-foreground">{t('grid.rows', { count: data.totalCount })}</span>
      <div className="flex min-w-0 flex-wrap items-center gap-2">
        <Button
          type="button"
          variant="outline"
          size="sm"
          aria-label={t('grid.previousPage')}
          disabled={!data.hasPreviousPage || grid.query.page <= 1}
          onClick={() => grid.setPage(grid.query.page - 1)}
        >
          <ChevronLeft className="mr-1 h-4 w-4" aria-hidden="true" />{t('grid.previous')}
        </Button>
        <span aria-live="polite" className="font-medium tabular-nums">
          {t('grid.page', { page: grid.query.page, total: totalPages })}
        </span>
        <Button
          type="button"
          variant="outline"
          size="sm"
          aria-label={t('grid.nextPage')}
          disabled={!data.hasNextPage}
          onClick={() => grid.setPage(grid.query.page + 1)}
        >{t('grid.next')}
          <ChevronRight className="ml-1 h-4 w-4" aria-hidden="true" />
        </Button>
      </div>
      <label className="inline-flex items-center gap-2">
        <span className="text-muted-foreground">{t('grid.rowsPerPage')}</span>
        <select
          aria-label={t('grid.rowsPerPage')}
          className="h-9 max-w-full rounded-md border border-input bg-card px-2 text-sm shadow-sm focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background"
          value={data.pageSize}
          onChange={(event) => grid.setPageSize(Number(event.target.value))}
        >
          {sizes.map((size) => (
            <option key={size} value={size}>
              {size}
            </option>
          ))}
        </select>
      </label>
    </nav>
  )
}
