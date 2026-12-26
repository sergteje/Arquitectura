import { useUiLocale, t } from '@/lib/uiText'
import { useEffect, useRef, useState } from 'react'
import { ChevronLeft, ChevronRight, Columns3 } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Checkbox } from '@/components/ui/checkbox'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'

export interface DataGridColumnMenuProps {
  label?: string
  className?: string
}

const pinSelectClass =
  'h-7 rounded-sm border border-input bg-transparent px-1 text-xs focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring disabled:opacity-50'

export function DataGridColumnMenu({ label = t('grid.columns'), className }: DataGridColumnMenuProps) {
  useUiLocale()
  const grid = useDataGridContext()
  const [open, setOpen] = useState(false)
  const containerRef = useRef<HTMLDivElement>(null)
  const canReorder = Boolean(grid.definition?.capabilities.columnReorder)
  const canPin = Boolean(grid.definition?.capabilities.columnPinning)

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
          className="absolute right-0 z-50 mt-1 min-w-72 rounded-md border border-border bg-popover p-1 text-popover-foreground shadow-md"
        >
          {grid.columns.map((column) => {
            const visible = grid.visual.columnVisibility[column.key] !== false
            const disabled = column.alwaysVisible
            const orderIndex = grid.visual.columnOrder.indexOf(column.key)
            const pinned = grid.visual.columnPinning.left.includes(column.key)
              ? 'left'
              : grid.visual.columnPinning.right.includes(column.key)
                ? 'right'
                : ''
            const orderLength = grid.visual.columnOrder.length

            return (
              <div
                key={column.key}
                role="group"
                aria-label={column.title}
                className="flex items-center gap-1 rounded-sm px-1 py-1 hover:bg-accent/40"
              >
                <label
                  role="menuitemcheckbox"
                  aria-checked={visible}
                  aria-disabled={disabled || undefined}
                  className={cn(
                    'flex flex-1 cursor-pointer items-center gap-2 rounded-sm px-1 text-sm',
                    disabled && 'cursor-not-allowed opacity-50',
                  )}
                >
                  <Checkbox
                    checked={visible}
                    disabled={disabled}
                    onCheckedChange={(checked) => grid.setColumnVisibility(column.key, checked)}
                    aria-label={t('grid.toggleColumn', { column: column.title })}
                  />
                  <span>{column.title}</span>
                </label>

                {canPin && (
                  <select
                    aria-label={t('grid.pinColumn', { column: column.title })}
                    value={pinned}
                    disabled={!column.pinnable}
                    className={pinSelectClass}
                    onChange={(event) =>
                      grid.setColumnPinned(
                        column.key,
                        event.target.value === 'left' || event.target.value === 'right'
                          ? event.target.value
                          : null,
                      )
                    }
                  >
                    <option value="">{t('common.none')}</option>
                    <option value="left">{t('grid.pinLeft')}</option>
                    <option value="right">{t('grid.pinRight')}</option>
                  </select>
                )}

                {canReorder && (
                  <>
                    <button
                      type="button"
                      aria-label={t('grid.moveLeft', { column: column.title })}
                      disabled={!column.reorderable || orderIndex <= 0}
                      className="rounded-sm p-1 hover:bg-accent disabled:pointer-events-none disabled:opacity-40"
                      onClick={() => grid.moveColumn(column.key, orderIndex - 1)}
                    >
                      <ChevronLeft className="h-3.5 w-3.5" aria-hidden="true" />
                    </button>
                    <button
                      type="button"
                      aria-label={t('grid.moveRight', { column: column.title })}
                      disabled={
                        !column.reorderable || orderIndex === -1 || orderIndex >= orderLength - 1
                      }
                      className="rounded-sm p-1 hover:bg-accent disabled:pointer-events-none disabled:opacity-40"
                      onClick={() => grid.moveColumn(column.key, orderIndex + 1)}
                    >
                      <ChevronRight className="h-3.5 w-3.5" aria-hidden="true" />
                    </button>
                  </>
                )}
              </div>
            )
          })}
        </div>
      )}
    </div>
  )
}
