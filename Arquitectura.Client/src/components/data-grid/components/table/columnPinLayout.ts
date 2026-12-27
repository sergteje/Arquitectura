import { useLayoutEffect, type CSSProperties, type RefObject } from 'react'
import type { GridTableInstance } from './GridTableContext'

type Side = 'start' | 'end'
const MIN_SCROLLABLE_WIDTH = 24

/** TanStack v9 exposes separate visible regions; the ordinary leaf order does not apply pinning. */
export function gridVisibleColumns(table: GridTableInstance) {
  const start = table.getStartVisibleLeafColumns()
  const end = table.getEndVisibleLeafColumns()
  if (!start.length && !end.length) return table.getVisibleLeafColumns()
  return [...start, ...table.getCenterVisibleLeafColumns(), ...end]
}

function pinPresentation(side: Side, index: number | 'aux', header: boolean) {
  const auxiliary = index === 'aux'
  const slot = `${side}-${index}`
  const inset = side === 'start' ? 'insetInlineStart' : 'insetInlineEnd'
  const style: CSSProperties = {
    position: `var(--grid-pin-${auxiliary ? 'aux-' : ''}position, relative)` as CSSProperties['position'],
    [inset]: `var(--grid-pin-${slot}, auto)`,
    zIndex: `var(--grid-pin-${auxiliary ? 'aux-' : ''}${header ? 'header' : 'cell'}-z, auto)`,
  }
  return {
    style,
    attributes: { 'data-grid-pin-slot': slot, 'data-grid-pin-side': side },
    className: header ? 'bg-muted' : 'bg-card group-hover/row:bg-accent group-data-[group-row=true]/row:bg-muted group-data-[state=selected]/row:bg-accent',
  }
}

export function gridColumnPin(table: GridTableInstance, id: string, header = false) {
  const column = table.getColumn(id)
  const side = column?.getIsPinned()
  return column && side ? pinPresentation(side, column.getPinnedIndex(), header) : undefined
}

export function gridAuxiliaryPin(table: GridTableInstance, side: Side, header = false) {
  const visible = side === 'start' ? table.getStartVisibleLeafColumns() : table.getEndVisibleLeafColumns()
  return visible.length > 0 ? pinPresentation(side, 'aux', header) : undefined
}

interface Slot { name: string; side: Side; width: number }

/** Native auto-layout table widths can differ from requested TanStack sizes. Measure
 * actual header widths and publish offsets to the same header/body CSS variables.
 * Never occlude all scrollable columns: on a narrow viewport keep auxiliary
 * selection/actions scrollable first; if even the pinned columns cannot fit,
 * retain their order without sticky positioning until space becomes available.
 */
export function useGridPinLayout(scrollRef: RefObject<HTMLDivElement | null>, layoutKey: string, mounted: boolean) {
  useLayoutEffect(() => {
    const scroll = scrollRef.current
    if (!mounted || !scroll) return
    const headers = Array.from(scroll.querySelectorAll<HTMLTableCellElement>('thead th[data-grid-pin-slot]'))
    if (headers.length === 0) return
    const measure = () => {
      const slots: Slot[] = headers.map(header => ({
        name: header.dataset.gridPinSlot!,
        side: header.dataset.gridPinSide as Side,
        width: header.getBoundingClientRect().width,
      }))
      const width = slots.reduce((sum, item) => item.name.endsWith('-aux') ? sum : sum + item.width, 0)
      const auxiliaryWidth = slots.reduce((sum, item) => item.name.endsWith('-aux') ? sum + item.width : sum, 0)
      const available = Math.max(0, scroll.clientWidth - MIN_SCROLLABLE_WIDTH)
      const fitColumns = width <= available
      const fitAuxiliary = fitColumns && width + auxiliaryWidth <= available
      const apply = (auxiliary: boolean, enabled: boolean) => {
        const prefix = `--grid-pin-${auxiliary ? 'aux-' : ''}`
        scroll.style.setProperty(prefix + 'position', enabled ? 'sticky' : 'relative')
        scroll.style.setProperty(prefix + 'header-z', enabled ? '2' : 'auto')
        scroll.style.setProperty(prefix + 'cell-z', enabled ? '1' : 'auto')
      }
      apply(false, fitColumns)
      apply(true, fitAuxiliary)
      for (const side of ['start', 'end'] as const) {
        const region = slots.filter(item => item.side === side)
        if (side === 'end') region.reverse()
        let offset = 0
        for (const slot of region) {
          const enabled = slot.name.endsWith('-aux') ? fitAuxiliary : fitColumns
          scroll.style.setProperty(`--grid-pin-${slot.name}`, enabled ? `${offset}px` : 'auto')
          if (enabled) offset += slot.width
        }
        // Native focus/scrollIntoView should reserve the opaque pinned rails.
        if (side === 'start') scroll.style.scrollPaddingInlineStart = `${offset}px`
        else scroll.style.scrollPaddingInlineEnd = `${offset}px`
      }
    }
    measure()
    const observer = typeof ResizeObserver === 'undefined' ? null : new ResizeObserver(measure)
    observer?.observe(scroll)
    headers.forEach(header => observer?.observe(header))
    return () => {
      observer?.disconnect()
      scroll.style.removeProperty('scroll-padding-inline-start')
      scroll.style.removeProperty('scroll-padding-inline-end')
    }
    // layoutKey includes actual visible order and pin assignments, not row data.
  }, [scrollRef, layoutKey, mounted])
}


/** Focus keeps the native vertical behavior (including virtualized rows). Browsers
 * may not honor scroll padding for focus, so reveal only a centre cell obscured
 * by an active pinned rail; moving between sticky cells must not jump the grid.
 */
export function focusGridCell(cell: HTMLTableCellElement, scroll: HTMLDivElement | null) {
  const horizontal = scroll?.scrollLeft ?? 0
  const pinned = Boolean(cell.dataset.gridPinSide) && getComputedStyle(cell).position === 'sticky'
  cell.focus()
  if (!scroll) return
  if (pinned) {
    if (scroll.scrollLeft !== horizontal) scroll.scrollLeft = horizontal
    return
  }
  // The supported UI locales ES/EN use LTR; these are the measured active rails.
  const start = Number.parseFloat(scroll.style.scrollPaddingInlineStart) || 0
  const end = Number.parseFloat(scroll.style.scrollPaddingInlineEnd) || 0
  const available = scroll.clientWidth - start - end
  if ((!start && !end) || available <= 0) return
  const left = scroll.getBoundingClientRect().left + scroll.clientLeft + start
  const right = left + available
  const rect = cell.getBoundingClientRect()
  if (rect.width <= available) {
    if (rect.left < left) scroll.scrollLeft += rect.left - left
    else if (rect.right > right) scroll.scrollLeft += rect.right - right
    return
  }
  // A column wider than the centre cannot fit whole; expose a useful portion.
  const visible = Math.min(rect.right, right) - Math.max(rect.left, left)
  if (visible < Math.min(MIN_SCROLLABLE_WIDTH, available)) {
    scroll.scrollLeft += rect.left >= left ? rect.left - left : rect.right - right
  }
}
