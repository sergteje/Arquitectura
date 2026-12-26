import { useUiLocale, t } from '@/lib/uiText'
import { useRef } from 'react'
import { useDataGridContext } from '../../core/DataGridContext'
import type { GridColumnDefinition } from '../../types/grid'

export interface ColumnResizerProps {
  column: GridColumnDefinition
}

export function ColumnResizer({ column }: ColumnResizerProps) {
  useUiLocale()
  const grid = useDataGridContext()
  const startX = useRef(0)
  const startWidth = useRef(0)
  const currentWidth = grid.visual.columnSizing[column.key] ?? column.width ?? 100

  if (!column.resizable || !grid.definition?.capabilities.columnResize) {
    return null
  }

  const adjustWidth = (delta: number) => {
    grid.setColumnWidth(column.key, currentWidth + delta)
  }

  return (
    <span
      role="separator"
      aria-orientation="vertical"
      aria-label={t('grid.resize', { column: column.title })}
      aria-valuenow={Math.round(currentWidth)}
      aria-valuemin={column.minWidth ?? undefined}
      aria-valuemax={column.maxWidth ?? undefined}
      tabIndex={0}
      className="absolute right-0 top-0 h-full w-1.5 cursor-col-resize select-none hover:bg-primary/40 focus-visible:bg-primary/50 focus-visible:outline-none"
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
        event.preventDefault()
        startX.current = event.clientX
        startWidth.current = currentWidth
        const onMove = (moveEvent: PointerEvent) => {
          grid.setColumnWidth(column.key, startWidth.current + moveEvent.clientX - startX.current)
        }
        const onUp = () => {
          window.removeEventListener('pointermove', onMove)
          window.removeEventListener('pointerup', onUp)
        }
        window.addEventListener('pointermove', onMove)
        window.addEventListener('pointerup', onUp)
      }}
    />
  )
}
