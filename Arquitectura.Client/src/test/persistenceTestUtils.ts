import type {
  BroadcastChannelLike,
  GridPersistenceProvider,
} from '@/components/data-grid/persistence'

export function createMemoryStorage(): Storage {
  const values = new Map<string, string>()
  return {
    get length() {
      return values.size
    },
    clear() {
      values.clear()
    },
    getItem(key: string) {
      return values.has(key) ? values.get(key) ?? null : null
    },
    key(index: number) {
      return [...values.keys()][index] ?? null
    },
    removeItem(key: string) {
      values.delete(key)
    },
    setItem(key: string, value: string) {
      values.set(key, value)
    },
  }
}

export interface MemoryPersistenceProvider<T> extends GridPersistenceProvider<T> {
  value: T | null
}

export function createMemoryProvider<T>(initial: T | null = null): MemoryPersistenceProvider<T> {
  return {
    value: initial,
    async load() {
      return this.value
    },
    async save(value: T) {
      this.value = value
    },
    async remove() {
      this.value = null
    },
  }
}

interface FakeChannel extends BroadcastChannelLike {
  name: string
  closed: boolean
}

export interface FakeBroadcastBus {
  channels: FakeChannel[]
  factory: (name: string) => BroadcastChannelLike
}

export function createFakeBroadcastBus(): FakeBroadcastBus {
  const channels: FakeChannel[] = []
  return {
    channels,
    factory(name: string) {
      const channel: FakeChannel = {
        name,
        closed: false,
        onmessage: null,
        postMessage(message: unknown) {
          for (const target of channels) {
            if (target !== channel && !target.closed && target.name === name && target.onmessage) {
              target.onmessage({ data: message } as MessageEvent)
            }
          }
        },
        close() {
          channel.closed = true
        },
      }
      channels.push(channel)
      return channel
    },
  }
}
