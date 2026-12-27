import { useUiLocale, t } from '@/lib/uiText'
import { useRef } from 'react'
import { X } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'

export interface DataGridSelectionBarProps {
  className?: string
  onClearFocus?: () => void
}

export function DataGridSelectionBar({ className, onClearFocus }: DataGridSelectionBarProps) {
  useUiLocale()
  const grid = useDataGridContext()
  const clearButton = useRef<HTMLButtonElement>(null)
  if (!grid.definition?.capabilities.selection || grid.selectedRowCount === 0) {
    return null
  }

  return (
    <div
      className={cn(
        'flex min-w-0 flex-wrap items-center gap-2 text-sm text-accent-foreground',
        className,
      )}
    >
      <div role="status" aria-live="polite" className="flex min-w-0 flex-wrap items-center gap-2">
        <span className="font-semibold">{t('grid.selected', { count: grid.selectedRowCount })}</span>
        <span className="text-xs text-accent-foreground">
          {grid.allMatchingSelected ? t('grid.allMatching') : t('grid.explicitSelection')}
        </span>
      </div>
      {!grid.allMatchingSelected && grid.data && grid.data.totalCount > grid.selectedRowCount
        && grid.tableKey && !grid.isFetching && (
          <Button type="button" variant="outline" size="sm" onClick={(event) => {
            if (document.activeElement === event.currentTarget) clearButton.current?.focus()
            grid.selectAllMatching()
          }}>
            {t('grid.selectAllMatching', { count: grid.data.totalCount })}
          </Button>
        )}
      <Button
        ref={clearButton}
        type="button"
        variant="ghost"
        size="sm"
        className="h-7 px-2"
        onClick={(event) => {
          if (document.activeElement === event.currentTarget) onClearFocus?.()
          grid.clearSelection()
        }}
      >
        <X className="mr-1 h-3.5 w-3.5" aria-hidden="true" />{t('grid.clearSelection')}
      </Button>
    </div>
  )
}
