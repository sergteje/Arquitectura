import { useId, useLayoutEffect, useRef, useState, type KeyboardEvent } from 'react'

export const gridPopupClass =
  'fixed z-50 max-w-[calc(100vw-1rem)] overflow-auto rounded-lg border border-border bg-popover text-popover-foreground shadow-lg outline-none'

/** Grid controls contain form fields as well as action items, so keep native Tab
 * navigation, constrain the open panel to the viewport, and return focus on Escape.
 */
export function useGridPopup(align: 'start' | 'end' = 'end') {
  const [open, setOpen] = useState(false)
  const id = useId()
  const containerRef = useRef<HTMLDivElement>(null)
  const triggerRef = useRef<HTMLButtonElement>(null)
  const panelRef = useRef<HTMLDivElement>(null)

  useLayoutEffect(() => {
    const trigger = triggerRef.current
    const panel = panelRef.current
    if (!open || !trigger || !panel) return

    const place = () => {
      const anchor = trigger.getBoundingClientRect()
      const margin = 8
      const gap = 4
      const below = Math.max(0, window.innerHeight - anchor.bottom - margin - gap)
      const above = Math.max(0, anchor.top - margin - gap)
      const naturalHeight = panel.scrollHeight
      const placeBelow = below >= naturalHeight || below >= above
      const available = placeBelow ? below : above
      panel.style.maxHeight = `${available}px`
      const width = panel.getBoundingClientRect().width
      const left = align === 'start' ? anchor.left : anchor.right - width
      panel.style.left = `${Math.max(margin, Math.min(left, window.innerWidth - width - margin))}px`
      panel.style.top = `${placeBelow ? anchor.bottom + gap : Math.max(margin, anchor.top - gap - panel.getBoundingClientRect().height)}px`
    }
    const dismissOutside = (event: PointerEvent) => {
      if (event.target instanceof Node && !containerRef.current?.contains(event.target)) setOpen(false)
    }
    place()
    const first = panel.querySelector<HTMLElement>('button:not(:disabled), input:not(:disabled), select:not(:disabled)')
    const initialFocus = first ?? panel
    initialFocus.focus({ preventScroll: true })
    window.addEventListener('resize', place)
    window.addEventListener('scroll', place, true)
    document.addEventListener('pointerdown', dismissOutside)
    const observer = typeof ResizeObserver === 'undefined' ? null : new ResizeObserver(place)
    observer?.observe(panel)
    observer?.observe(trigger)
    return () => {
      observer?.disconnect()
      window.removeEventListener('resize', place)
      window.removeEventListener('scroll', place, true)
      document.removeEventListener('pointerdown', dismissOutside)
    }
  }, [align, open])

  const onKeyDown = (event: KeyboardEvent) => {
    if (!open || event.key !== 'Escape') return
    event.preventDefault()
    event.stopPropagation()
    setOpen(false)
    triggerRef.current?.focus()
  }

  return { open, setOpen, id, containerRef, triggerRef, panelRef, onKeyDown }
}
