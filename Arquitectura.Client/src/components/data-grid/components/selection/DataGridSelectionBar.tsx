import { X } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'

export interface DataGridSelectionBarProps {
  className?: string
}

export function DataGridSelectionBar({ className }: DataGridSelectionBarProps) {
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
      <span className="font-semibold">{grid.selectedRowCount} selected</span>
      <span className="text-xs text-muted-foreground">
        {grid.allMatchingSelected ? 'All matching rows (live filter)' : 'Explicit row selection'}
      </span>
      {!grid.allMatchingSelected && grid.data && grid.data.totalCount > grid.selectedRowCount
        && grid.tableKey && !grid.isFetching && (
          <Button type="button" variant="outline" size="sm" onClick={grid.selectAllMatching}>
            Select all {grid.data.totalCount} matching
          </Button>
        )}
      <Button
        type="button"
        variant="ghost"
        size="sm"
        className="h-7 px-2"
        onClick={grid.clearSelection}
      >
        <X className="mr-1 h-3.5 w-3.5" aria-hidden="true" />
        Clear selection
      </Button>
    </div>
  )
}
