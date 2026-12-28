import { useEffect, useId, useRef, useState, type ReactNode } from 'react'
import { GripVertical } from 'lucide-react'

const minimum = 30
const maximum = 65
const defaultWidth = 45
const splitBreakpoint = 640
const handleWidth = 24
const clamp = (width: number) => Math.min(maximum, Math.max(minimum, Math.round(width)))

/** Local width state survives stacked layouts; content and their owners stay mounted. */
export function ResizablePanels({ label, primaryLabel, primary, detail }: {
  label: string
  primaryLabel: string
  primary: ReactNode
  detail: ReactNode
}) {
  const panelId = useId()
  const container = useRef<HTMLDivElement>(null)
  const primaryPanel = useRef<HTMLElement>(null)
  const handle = useRef<HTMLDivElement>(null)
  const drag = useRef<{ pointerId: number; x: number; start: number; available: number } | null>(null)
  const [split, setSplit] = useState(false)
  const [width, setWidth] = useState(defaultWidth)

  useEffect(() => {
    const node = container.current
    if (!node || typeof ResizeObserver === 'undefined') return
    const observer = new ResizeObserver(entries => {
      const next = entries[0].contentRect.width >= splitBreakpoint
      if (!next) {
        const active = drag.current
        drag.current = null
        if (active) {
          setWidth(active.start)
          if (handle.current?.hasPointerCapture(active.pointerId)) handle.current.releasePointerCapture(active.pointerId)
        }
        if (document.activeElement === handle.current) primaryPanel.current?.focus()
      }
      setSplit(next)
    })
    observer.observe(node)
    return () => observer.disconnect()
  }, [])

  return <div ref={container} data-panel-layout={split ? 'split' : 'stacked'}
    className="grid min-w-0 overflow-hidden rounded-lg border bg-card"
    style={split ? { gridTemplateColumns: `minmax(0, ${width}fr) ${handleWidth}px minmax(0, ${100 - width}fr)` } : undefined}>
    <section ref={primaryPanel} id={panelId} aria-label={primaryLabel} tabIndex={-1}
      className="min-w-0 space-y-3 p-3 focus-visible:outline-2 focus-visible:outline-ring focus-visible:outline-offset-[-2px]">
      {primary}
    </section>
    <div ref={handle} role="separator" aria-label={label} aria-orientation="vertical" aria-controls={panelId}
      aria-valuemin={minimum} aria-valuemax={maximum} aria-valuenow={width} tabIndex={split ? 0 : -1}
      hidden={!split} className="touch-none cursor-col-resize select-none items-center justify-center bg-muted text-muted-foreground hover:bg-accent focus-visible:outline-2 focus-visible:outline-ring focus-visible:outline-offset-[-2px]"
      style={split ? { display: 'flex' } : undefined}
      onKeyDown={event => {
        const offsets: Record<string, number> = { ArrowLeft: -5, ArrowRight: 5 }
        if (event.key === 'Escape' && drag.current) {
          const active = drag.current
          drag.current = null
          setWidth(active.start)
          if (event.currentTarget.hasPointerCapture(active.pointerId)) event.currentTarget.releasePointerCapture(active.pointerId)
        } else if (event.key === 'Home') setWidth(minimum)
        else if (event.key === 'End') setWidth(maximum)
        else if (event.key in offsets) setWidth(current => clamp(current + offsets[event.key]))
        else return
        event.preventDefault()
      }}
      onPointerDown={event => {
        if (event.button !== 0 || drag.current || !container.current) return
        const available = container.current.getBoundingClientRect().width - handleWidth
        if (available <= 0) return
        event.preventDefault()
        event.currentTarget.focus()
        event.currentTarget.setPointerCapture(event.pointerId)
        drag.current = { pointerId: event.pointerId, x: event.clientX, start: width, available }
      }}
      onPointerMove={event => {
        const active = drag.current
        if (!active || active.pointerId !== event.pointerId) return
        setWidth(clamp(active.start + (event.clientX - active.x) * 100 / active.available))
      }}
      onPointerUp={event => {
        if (drag.current?.pointerId === event.pointerId) drag.current = null
      }}
      onPointerCancel={event => {
        if (drag.current?.pointerId !== event.pointerId) return
        setWidth(drag.current.start)
        drag.current = null
      }}
      onLostPointerCapture={event => {
        if (drag.current?.pointerId === event.pointerId) drag.current = null
      }}>
      <GripVertical className="size-4" aria-hidden="true"/>
    </div>
    <div className="min-w-0 space-y-3 border-t p-3 data-[split=true]:border-t-0" data-split={split}>{detail}</div>
  </div>
}
