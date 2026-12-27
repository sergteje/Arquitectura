import { describe, expect, it, vi } from 'vitest'
import { focusGridCell } from '@/components/data-grid/components/table/columnPinLayout'

function setup(left: number, width: number) {
  const scroll = document.createElement('div')
  const cell = document.createElement('td')
  Object.defineProperties(scroll, { clientWidth: { value: 300 }, clientLeft: { value: 0 } })
  scroll.style.scrollPaddingInlineStart = '100px'
  scroll.style.scrollPaddingInlineEnd = '80px'
  scroll.scrollLeft = 150
  vi.spyOn(scroll, 'getBoundingClientRect').mockReturnValue(new DOMRect(0, 0, 300, 200))
  vi.spyOn(cell, 'getBoundingClientRect').mockReturnValue(new DOMRect(left, 30, width, 35))
  const focus = vi.spyOn(cell, 'focus').mockImplementation(() => undefined)
  return { scroll, cell, focus }
}

describe('focus with opaque pinned grid rails', () => {
  it.each([[60, 30, 110], [230, 30, 190]])('reveals a centre cell obscured on either side (%s)', (left, width, expected) => {
    const { scroll, cell, focus } = setup(left, width)
    focusGridCell(cell, scroll)
    expect(focus).toHaveBeenCalledOnce()
    expect(scroll.scrollLeft).toBe(expected)
  })

  it('keeps an already usable oversized cell in view without jumping', () => {
    const { scroll, cell } = setup(20, 230)
    focusGridCell(cell, scroll)
    expect(scroll.scrollLeft).toBe(150)
  })

  it('preserves horizontal position if native focus tries to scroll an active sticky cell', () => {
    const { scroll, cell, focus } = setup(0, 100)
    cell.dataset.gridPinSide = 'start'
    const computed = vi.spyOn(globalThis, 'getComputedStyle').mockReturnValueOnce({ position: 'sticky' } as CSSStyleDeclaration)
    try {
      focus.mockImplementation(() => { scroll.scrollLeft = 0 })
      focusGridCell(cell, scroll)
      expect(scroll.scrollLeft).toBe(150)
    } finally { computed.mockRestore() }
  })

  it('leaves native focus behavior untouched when no sticky rail is active', () => {
    const { scroll, cell, focus } = setup(0, 30)
    scroll.style.scrollPaddingInlineStart = '0px'
    scroll.style.scrollPaddingInlineEnd = '0px'
    focus.mockImplementation(() => { scroll.scrollLeft = 20 })
    focusGridCell(cell, scroll)
    expect(scroll.scrollLeft).toBe(20)
  })
})
