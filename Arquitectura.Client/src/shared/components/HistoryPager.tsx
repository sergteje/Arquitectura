import { Button } from '@/components/ui/button'
import { t, useUiLocale } from '@/lib/uiText'

interface Props {
  label: string
  page: number
  totalCount: number
  pageSize: number
  maxPage: number
  onPageChange: (page: number) => void
}

/** Controlled pager for a bounded event projection; the feature owns its query and permissions. */
export function HistoryPager({ label, page, totalCount, pageSize, maxPage, onPageChange }: Props) {
  const number = new Intl.NumberFormat(useUiLocale())
  return <nav aria-label={label} className="flex min-w-0 flex-wrap items-center justify-between gap-3 border-t border-border pt-3 text-sm">
    <span role="status" className="min-w-0 tabular-nums text-muted-foreground">{t('workflow.history.page', { page: number.format(page), total: number.format(totalCount) })}</span>
    <div className="flex flex-wrap gap-2">
      <Button type="button" variant="outline" size="sm" disabled={page <= 1} onClick={() => onPageChange(page - 1)}>{t('workflow.history.previous')}</Button>
      <Button type="button" variant="outline" size="sm" disabled={page >= maxPage || page * pageSize >= totalCount} onClick={() => onPageChange(page + 1)}>{t('workflow.history.next')}</Button>
    </div>
  </nav>
}
