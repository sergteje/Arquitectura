import { vi } from 'vitest'
import '@testing-library/jest-dom'

// Browser-only mocks: architecture tests deliberately run in the node environment.
if (typeof window !== 'undefined') {
  const localStorageMock = {
    getItem: vi.fn(),
    setItem: vi.fn(),
    removeItem: vi.fn(),
    clear: vi.fn(),
  }
  vi.stubGlobal('localStorage', localStorageMock)

  Object.defineProperty(window, 'location', {
    configurable: true,
    value: new URL('http://localhost'),
  })
}
