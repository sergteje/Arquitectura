import { useUiLocale, t } from '@/lib/uiText'
import { useCallback, useRef, type PointerEvent } from 'react'
import { useDataGridContext } from '../../core/DataGridContext'
import type { GridColumnDefinition } from '../../types/grid'

export interface ColumnResizerProps {
  column: GridColumnDefinition
}

export function ColumnResizer({ column }: ColumnResizerProps) {
  useUiLocale()
  const grid = useDataGridContext()
  const drag = useRef<{ pointerId: number; startX: number; startWidth: number } | null>(null)
  const clearOnDetach = useCallback((element: HTMLSpanElement | null) => {
    if (!element) drag.current = null
  }, [])
  const currentWidth = grid.visual.columnSizing[column.key] ?? column.width ?? 100

  if (!column.resizable || !grid.definition?.capabilities.columnResize) {
    return null
  }

  const adjustWidth = (delta: number) => {
    grid.setColumnWidth(column.key, currentWidth + delta)
  }

  const endDrag = (event: PointerEvent<HTMLSpanElement>) => {
    if (drag.current?.pointerId === event.pointerId) drag.current = null
  }

  return (
    <span
      ref={clearOnDetach}
      role="separator"
      aria-orientation="vertical"
      aria-label={t('grid.resize', { column: column.title })}
      aria-valuenow={Math.round(currentWidth)}
      aria-valuemin={column.minWidth ?? undefined}
      aria-valuemax={column.maxWidth ?? undefined}
      tabIndex={0}
      className="absolute right-0 top-0 h-full w-1.5 cursor-col-resize touch-none select-none hover:bg-primary/40 focus-visible:bg-primary/50 focus-visible:outline-none"
      onKeyDown={(event) => {
        if (event.key === 'ArrowLeft') {
          event.preventDefault()
          adjustWidth(-10)
        } else if (event.key === 'ArrowRight') {
          event.preventDefault()
          adjustWidth(10)
        }
      }}
      onPointerDown={(event) => {
        if (event.button !== 0 || drag.current) return
        event.preventDefault()
        event.currentTarget.setPointerCapture(event.pointerId)
        drag.current = { pointerId: event.pointerId, startX: event.clientX, startWidth: currentWidth }
      }}
      onPointerMove={(event) => {
        const active = drag.current
        if (active?.pointerId !== event.pointerId) return
        grid.setColumnWidth(column.key, active.startWidth + event.clientX - active.startX)
      }}
      onPointerUp={endDrag}
      onPointerCancel={endDrag}
      onLostPointerCapture={endDrag}
    />
  )
}
