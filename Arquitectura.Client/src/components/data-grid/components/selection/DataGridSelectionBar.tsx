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
        'inline-flex items-center gap-2 rounded-md border border-border bg-muted/50 px-2 py-1 text-sm',
        className,
      )}
      role="status"
      aria-live="polite"
    >
      <span>{grid.selectedRowCount} selected</span>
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
