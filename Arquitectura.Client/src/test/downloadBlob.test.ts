import { afterEach, describe, expect, it, vi } from 'vitest'
import { downloadBlob } from '@/shared/utils/downloadBlob'

afterEach(() => {
  vi.useRealTimers()
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

describe('downloadBlob', () => {
  it.each([false, true])('removes its temporary anchor and revokes the URL (click throws: %s)', throws => {
    vi.useFakeTimers()
    const createObjectURL = vi.fn(() => 'blob:fixture')
    const revokeObjectURL = vi.fn()
    vi.stubGlobal('URL', Object.assign(class extends URL {}, { createObjectURL, revokeObjectURL }))
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
      expect(document.body.contains(this)).toBe(true)
      expect(this.download).toBe('fixture.csv')
      expect(this.getAttribute('href')).toBe('blob:fixture')
      if (throws) throw new Error('test click')
    })
    const blob = new Blob(['fixture'], { type: 'text/csv' })
    if (throws) expect(() => downloadBlob(blob, 'fixture.csv')).toThrow('test click')
    else downloadBlob(blob, 'fixture.csv')
    expect(createObjectURL).toHaveBeenCalledWith(blob)
    expect(click).toHaveBeenCalledOnce()
    expect(document.querySelector('a[download="fixture.csv"]')).toBeNull()
    expect(revokeObjectURL).not.toHaveBeenCalled()
    vi.advanceTimersByTime(1000)
    expect(revokeObjectURL).toHaveBeenCalledExactlyOnceWith('blob:fixture')
  })
})
