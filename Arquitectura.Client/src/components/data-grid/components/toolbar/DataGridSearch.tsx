import { useUiLocale, t } from '@/lib/uiText'
import { Search, X } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'

export interface DataGridSearchProps {
  placeholder?: string
  label?: string
  className?: string
}

export function DataGridSearch({
  placeholder = t('grid.searchPlaceholder'),
  label = t('grid.search'),
  className,
}: DataGridSearchProps) {
  useUiLocale()
  const grid = useDataGridContext()
  if (!grid.definition?.capabilities.globalSearch) {
    return null
  }

  return (
    <div className={cn('relative flex min-w-0 flex-1 items-center sm:flex-initial', className)}>
      <Search
        className="pointer-events-none absolute left-2.5 h-4 w-4 text-muted-foreground"
        aria-hidden="true"
      />
      <Input
        type="search"
        aria-label={label}
        placeholder={placeholder}
        value={grid.query.search}
        onChange={(event) => grid.setSearch(event.target.value)}
        className="h-9 w-full min-w-0 pl-8 pr-9 sm:w-64"
      />
      {grid.query.search !== '' && (
        <Button
          type="button"
          variant="ghost"
          size="sm"
          aria-label={t('grid.clearSearch')}
          className="absolute right-1 h-7 w-7 p-0"
          onClick={() => grid.setSearch('')}
        >
          <X className="h-4 w-4" aria-hidden="true" />
        </Button>
      )}
    </div>
  )
}
