import { useUiLocale, t } from '@/lib/uiText'
import { X } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'

export interface DataGridSelectionBarProps {
  className?: string
}

export function DataGridSelectionBar({ className }: DataGridSelectionBarProps) {
  useUiLocale()
  const grid = useDataGridContext()
  if (!grid.definition?.capabilities.selection || grid.selectedRowCount === 0) {
    return null
  }

  return (
    <div
      className={cn(
        'flex flex-wrap items-center gap-2 rounded-md border border-primary/25 bg-primary/5 px-3 py-2 text-sm',
        className,
      )}
      role="status"
      aria-live="polite"
    >
      <span className="font-semibold">{t('grid.selected', { count: grid.selectedRowCount })}</span>
      <span className="text-xs text-muted-foreground">
        {grid.allMatchingSelected ? t('grid.allMatching') : t('grid.explicitSelection')}
      </span>
      {!grid.allMatchingSelected && grid.data && grid.data.totalCount > grid.selectedRowCount
        && grid.tableKey && !grid.isFetching && (
          <Button type="button" variant="outline" size="sm" onClick={grid.selectAllMatching}>
            {t('grid.selectAllMatching', { count: grid.data.totalCount })}
          </Button>
        )}
      <Button
        type="button"
        variant="ghost"
        size="sm"
        className="h-7 px-2"
        onClick={grid.clearSelection}
      >
        <X className="mr-1 h-3.5 w-3.5" aria-hidden="true" />{t('grid.clearSelection')}
      </Button>
    </div>
  )
}
