import type { GridPersistenceProvider } from '../types'

function resolveStorage(storage?: Storage): Storage | null {
  if (storage) {
    return storage
  }

  try {
    if (typeof window !== 'undefined' && window.localStorage) {
      return window.localStorage
    }
  } catch {
    return null
  }

  return null
}

export function createLocalStorageProvider<T>(
  key: string,
  storage?: Storage,
): GridPersistenceProvider<T> {
  const resolve = () => resolveStorage(storage)

  return {
    async load(): Promise<T | null> {
      const target = resolve()
      if (!target) {
        return null
      }

      try {
        const raw = target.getItem(key)
        if (raw === null) {
          return null
        }
        return JSON.parse(raw) as T
      } catch {
        return null
      }
    },
    async save(value: T): Promise<void> {
      const target = resolve()
      if (!target) {
        return
      }

      try {
        target.setItem(key, JSON.stringify(value))
      } catch {
        // Local storage can be unavailable or full; the grid keeps working in memory.
      }
    },
    async remove(): Promise<void> {
      const target = resolve()
      if (!target) {
        return
      }

      try {
        target.removeItem(key)
      } catch {
        // Ignore unavailable storage.
      }
    },
  }
}
