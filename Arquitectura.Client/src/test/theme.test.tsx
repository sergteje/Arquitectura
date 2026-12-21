import { act, renderHook } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ThemeProvider } from '@/components/ThemeProvider'
import { useTheme } from '@/lib/theme'

function createStorage(initial: Record<string, string> = {}): Storage {
  const data = new Map(Object.entries(initial))
  return {
    getItem: (key: string) => data.get(key) ?? null,
    setItem: (key: string, value: string) => {
      data.set(key, value)
    },
    removeItem: (key: string) => {
      data.delete(key)
    },
    clear: () => data.clear(),
    key: (index: number) => Array.from(data.keys())[index] ?? null,
    get length() {
      return data.size
    },
  } as Storage
}

function createMatchMedia(initialMatches: boolean) {
  let matches = initialMatches
  const listeners = new Set<(event: MediaQueryListEvent) => void>()
  const media = {
    get matches() {
      return matches
    },
    media: '(prefers-color-scheme: dark)',
    onchange: null,
    addEventListener: (_type: string, listener: (event: MediaQueryListEvent) => void) => {
      listeners.add(listener)
    },
    removeEventListener: (_type: string, listener: (event: MediaQueryListEvent) => void) => {
      listeners.delete(listener)
    },
    addListener: () => {},
    removeListener: () => {},
    dispatchEvent: () => true,
  }

  return {
    media: media as unknown as MediaQueryList,
    setMatches(next: boolean) {
      matches = next
      listeners.forEach((listener) => listener({ matches: next } as MediaQueryListEvent))
    },
  }
}

describe('ThemeProvider', () => {
  beforeEach(() => {
    document.documentElement.classList.remove('dark')
    document.documentElement.style.colorScheme = ''
  })

  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('defaults to system and applies dark when the system prefers dark', () => {
    const storage = createStorage()
    const matchMedia = createMatchMedia(true)
    vi.stubGlobal('localStorage', storage)
    Object.defineProperty(window, 'matchMedia', {
      configurable: true,
      writable: true,
      value: () => matchMedia.media,
    })

    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })

    expect(result.current.theme).toBe('system')
    expect(result.current.resolvedTheme).toBe('dark')
    expect(document.documentElement.classList.contains('dark')).toBe(true)
    expect(document.documentElement.style.colorScheme).toBe('dark')
  })

  it('persists and applies an explicit theme', () => {
    const storage = createStorage()
    const matchMedia = createMatchMedia(false)
    vi.stubGlobal('localStorage', storage)
    Object.defineProperty(window, 'matchMedia', {
      configurable: true,
      writable: true,
      value: () => matchMedia.media,
    })

    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })

    act(() => result.current.setTheme('dark'))
    expect(storage.getItem('theme')).toBe('dark')
    expect(result.current.resolvedTheme).toBe('dark')
    expect(document.documentElement.classList.contains('dark')).toBe(true)

    act(() => result.current.setTheme('light'))
    expect(storage.getItem('theme')).toBe('light')
    expect(result.current.resolvedTheme).toBe('light')
    expect(document.documentElement.classList.contains('dark')).toBe(false)
    expect(document.documentElement.style.colorScheme).toBe('light')
  })

  it('follows system preference changes while in system mode', () => {
    const storage = createStorage()
    const matchMedia = createMatchMedia(false)
    vi.stubGlobal('localStorage', storage)
    Object.defineProperty(window, 'matchMedia', {
      configurable: true,
      writable: true,
      value: () => matchMedia.media,
    })

    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })
    expect(result.current.resolvedTheme).toBe('light')

    act(() => matchMedia.setMatches(true))

    expect(result.current.resolvedTheme).toBe('dark')
    expect(document.documentElement.classList.contains('dark')).toBe(true)
  })

  it('syncs theme changes from another tab through the storage event', () => {
    const storage = createStorage({ theme: 'light' })
    const matchMedia = createMatchMedia(false)
    vi.stubGlobal('localStorage', storage)
    Object.defineProperty(window, 'matchMedia', {
      configurable: true,
      writable: true,
      value: () => matchMedia.media,
    })

    const { result } = renderHook(() => useTheme(), { wrapper: ThemeProvider })
    expect(result.current.theme).toBe('light')

    act(() => {
      window.dispatchEvent(new StorageEvent('storage', { key: 'theme', newValue: 'dark' }))
    })

    expect(result.current.theme).toBe('dark')
    expect(document.documentElement.classList.contains('dark')).toBe(true)
  })

  it('falls back to light outside a ThemeProvider', () => {
    const { result } = renderHook(() => useTheme())

    expect(result.current.theme).toBe('light')
    expect(result.current.resolvedTheme).toBe('light')
  })
})
