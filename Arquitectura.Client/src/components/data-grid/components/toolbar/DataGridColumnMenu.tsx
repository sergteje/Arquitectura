import { useEffect, useRef, useState } from 'react'
import { Columns3 } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Checkbox } from '@/components/ui/checkbox'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'

export interface DataGridColumnMenuProps {
  label?: string
  className?: string
}

export function DataGridColumnMenu({ label = 'Columns', className }: DataGridColumnMenuProps) {
  const grid = useDataGridContext()
  const [open, setOpen] = useState(false)
  const containerRef = useRef<HTMLDivElement>(null)

  useEffect(() => {
    if (!open) return
    const onPointerDown = (event: MouseEvent) => {
      if (containerRef.current && !containerRef.current.contains(event.target as Node)) {
        setOpen(false)
      }
    }
    document.addEventListener('mousedown', onPointerDown)
    return () => document.removeEventListener('mousedown', onPointerDown)
  }, [open])

  if (!grid.definition?.capabilities.columnVisibility) {
    return null
  }

  return (
    <div
      ref={containerRef}
      className={cn('relative', className)}
      onKeyDown={(event) => {
        if (event.key === 'Escape') {
          setOpen(false)
        }
      }}
    >
      <Button
        type="button"
        variant="outline"
        size="sm"
        aria-haspopup="menu"
        aria-expanded={open}
        onClick={() => setOpen((previous) => !previous)}
      >
        <Columns3 className="mr-2 h-4 w-4" aria-hidden="true" />
        {label}
      </Button>
      {open && (
        <div
          role="menu"
          aria-label={label}
          className="absolute right-0 z-50 mt-1 min-w-48 rounded-md border border-border bg-popover p-1 text-popover-foreground shadow-md"
        >
          {grid.columns.map((column) => {
            const visible = grid.visual.columnVisibility[column.key] !== false
            const disabled = column.alwaysVisible
            return (
              <label
                key={column.key}
                role="menuitemcheckbox"
                aria-checked={visible}
                aria-disabled={disabled || undefined}
                className={cn(
                  'flex cursor-pointer items-center gap-2 rounded-sm px-2 py-1.5 text-sm',
                  disabled && 'cursor-not-allowed opacity-50',
                )}
              >
                <Checkbox
                  checked={visible}
                  disabled={disabled}
                  onCheckedChange={(checked) => grid.setColumnVisibility(column.key, checked)}
                  aria-label={`Toggle ${column.title}`}
                />
                <span>{column.title}</span>
              </label>
            )
          })}
        </div>
      )}
    </div>
  )
}
