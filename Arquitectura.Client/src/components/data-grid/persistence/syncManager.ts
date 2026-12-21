import type { GridSyncState } from '../core/state'
import type { GridDefinition, GridPreferences, GridPreferencesEnvelope } from '../types/grid'
import { GridDefinitionCache, GridPreferencesCache, createPreferencesCacheRecord } from './caches'
import { isPreferencesConflictError } from './remoteProvider'
import { reconcilePreferences } from './reconciliation'
import type {
  BroadcastChannelLike,
  GridDefinitionCacheRecord,
  GridPreferencesCacheRecord,
  GridRemotePreferencesProvider,
} from './types'

export interface GridPersistenceManagerOptions {
  tableKey: string
  userId: number | string
  definitionCache: GridDefinitionCache
  preferencesCache: GridPreferencesCache
  remoteProvider?: GridRemotePreferencesProvider | null
  debounceMs?: number
  maxRetries?: number
  retryDelayMs?: number
  broadcastChannelName?: string
  createBroadcastChannel?: (name: string) => BroadcastChannelLike | null
  now?: () => string
  onSyncStateChange?: (state: GridSyncState) => void
  onExternalPreferences?: (
    record: GridPreferencesCacheRecord | null,
    source: 'cache' | 'remote' | 'broadcast',
  ) => void
}

interface BroadcastMessage {
  type: 'preferences'
  sourceId: string
  tableKey: string
  userId: string
  record: GridPreferencesCacheRecord | null
}

function createDefaultChannel(name: string): BroadcastChannelLike | null {
  if (typeof BroadcastChannel === 'undefined') {
    return null
  }
  return new BroadcastChannel(name)
}

export class GridPersistenceManager {
  private readonly tableKey: string
  private readonly userId: string
  private readonly definitionCache: GridDefinitionCache
  private readonly preferencesCache: GridPreferencesCache
  private readonly remoteProvider: GridRemotePreferencesProvider | null
  private readonly debounceMs: number
  private readonly maxRetries: number
  private readonly retryDelayMs: number
  private readonly now: () => string
  private readonly onSyncStateChange?: (state: GridSyncState) => void
  private readonly onExternalPreferences?: (
    record: GridPreferencesCacheRecord | null,
    source: 'cache' | 'remote' | 'broadcast',
  ) => void
  private readonly instanceId = `${Date.now()}-${Math.random().toString(36).slice(2)}`
  private readonly channel: BroadcastChannelLike | null

  private cachedRecord: GridPreferencesCacheRecord | null = null
  private revision = 0
  private localVersion = 0
  private syncState: GridSyncState = { status: 'synced', error: null }
  private timer: ReturnType<typeof setTimeout> | null = null
  private flushPromise: Promise<boolean> | null = null

  constructor(options: GridPersistenceManagerOptions) {
    this.tableKey = options.tableKey
    this.userId = String(options.userId)
    this.definitionCache = options.definitionCache
    this.preferencesCache = options.preferencesCache
    this.remoteProvider = options.remoteProvider ?? null
    this.debounceMs = options.debounceMs ?? 800
    this.maxRetries = Math.max(1, options.maxRetries ?? 3)
    this.retryDelayMs = options.retryDelayMs ?? 300
    this.now = options.now ?? (() => new Date().toISOString())
    this.onSyncStateChange = options.onSyncStateChange
    this.onExternalPreferences = options.onExternalPreferences

    const channelName =
      options.broadcastChannelName
      ?? `datagrid:v1:${this.userId}:${this.tableKey}`
    const factory = options.createBroadcastChannel ?? createDefaultChannel
    this.channel = factory(channelName)
    if (this.channel) {
      this.channel.onmessage = (event) => this.handleBroadcast(event)
    }
  }

  getCachedRecord(): GridPreferencesCacheRecord | null {
    return this.cachedRecord
  }

  getRevision(): number {
    return this.revision
  }

  getSyncState(): GridSyncState {
    return this.syncState
  }

  private setSyncState(next: GridSyncState): void {
    if (
      this.syncState.status === next.status
      && this.syncState.error === next.error
    ) {
      return
    }
    this.syncState = next
    this.onSyncStateChange?.(next)
  }

  async loadCached(): Promise<{
    definition: GridDefinition | null
    preferencesRecord: GridPreferencesCacheRecord | null
  }> {
    const [definitionRecord, preferencesRecord] = await Promise.all([
      this.definitionCache.load(),
      this.preferencesCache.load(),
    ])
    this.cachedRecord = preferencesRecord
    this.revision = preferencesRecord?.revision ?? 0
    if (preferencesRecord?.pending && this.remoteProvider) {
      this.setSyncState({ status: 'pending', error: null })
      this.scheduleSync()
    }
    return {
      definition: definitionRecord?.definition ?? null,
      preferencesRecord,
    }
  }

  async cacheDefinition(definition: GridDefinition): Promise<void> {
    const record: GridDefinitionCacheRecord = {
      definition,
      cachedAt: this.now(),
    }
    try {
      await this.definitionCache.save(record.definition, record.cachedAt)
    } catch {
      // Definition caching is best effort.
    }
  }

  async loadRemote(): Promise<GridPreferencesEnvelope | null> {
    if (!this.remoteProvider) {
      return null
    }
    const envelope = await this.remoteProvider.load()
    this.revision = envelope.revision
    return envelope
  }

  async reconcileRemote(
    envelope: GridPreferencesEnvelope,
    definition: GridDefinition,
  ): Promise<GridPreferencesCacheRecord | null> {
    this.revision = envelope.revision
    const local = this.cachedRecord

    if (local?.pending) {
      const preferences = reconcilePreferences(local.preferences, definition)
      const record = createPreferencesCacheRecord(preferences, envelope.revision, {
        updatedAt: local.updatedAt,
        pending: true,
        cachedAt: this.now(),
      })
      this.cachedRecord = record
      try {
        await this.preferencesCache.save(record)
      } catch {
        // Keep the in-memory record even if local storage fails.
      }
      if (this.remoteProvider) {
        this.setSyncState({ status: 'pending', error: null })
        this.scheduleSync()
      }
      this.onExternalPreferences?.(record, 'remote')
      return record
    }

    if (envelope.preferences) {
      const preferences = reconcilePreferences(envelope.preferences, definition)
      const record = createPreferencesCacheRecord(preferences, envelope.revision, {
        updatedAt: envelope.updatedAt,
        pending: false,
        schemaVersion: envelope.schemaVersion,
        cachedAt: this.now(),
      })
      this.cachedRecord = record
      try {
        await this.preferencesCache.save(record)
      } catch {
        // Cache failures do not block the grid.
      }
      this.setSyncState({ status: 'synced', error: null })
      this.onExternalPreferences?.(record, 'remote')
      return record
    }

    this.cachedRecord = null
    try {
      await this.preferencesCache.remove()
    } catch {
      // Ignore cache removal failures.
    }
    this.setSyncState({ status: 'synced', error: null })
    this.onExternalPreferences?.(null, 'remote')
    return null
  }

  async savePreferences(preferences: GridPreferences): Promise<GridPreferencesCacheRecord> {
    this.localVersion += 1
    const hasRemote = this.remoteProvider !== null
    const record = createPreferencesCacheRecord(preferences, this.revision, {
      updatedAt: this.now(),
      pending: hasRemote,
      cachedAt: this.now(),
    })
    this.cachedRecord = record
    try {
      await this.preferencesCache.save(record)
    } catch {
      // Keep working in memory when local storage is unavailable.
    }
    this.broadcast(record)
    if (hasRemote) {
      this.setSyncState({ status: 'pending', error: null })
      this.scheduleSync()
    } else {
      this.setSyncState({ status: 'synced', error: null })
    }
    return record
  }

  async resetPreferences(): Promise<void> {
    this.localVersion += 1
    this.clearTimer()
    if (this.remoteProvider) {
      await this.remoteProvider.reset()
    }
    this.cachedRecord = null
    this.revision = 0
    try {
      await this.preferencesCache.remove()
    } catch {
      // Ignore cache removal failures.
    }
    this.broadcast(null)
    this.setSyncState({ status: 'synced', error: null })
  }

  private scheduleSync(): void {
    if (!this.remoteProvider) {
      return
    }
    this.clearTimer()
    this.timer = setTimeout(() => {
      this.timer = null
      void this.flush()
    }, Math.max(0, this.debounceMs))
  }

  private clearTimer(): void {
    if (this.timer !== null) {
      clearTimeout(this.timer)
      this.timer = null
    }
  }

  async flush(): Promise<boolean> {
    if (!this.remoteProvider) {
      return true
    }
    if (this.flushPromise) {
      return this.flushPromise
    }
    this.flushPromise = this.flushInternal().finally(() => {
      this.flushPromise = null
    })
    return this.flushPromise
  }

  private async flushInternal(): Promise<boolean> {
    const remote = this.remoteProvider
    if (!remote) {
      return true
    }

    const record = this.cachedRecord
    if (!record || !record.pending) {
      this.setSyncState({ status: 'synced', error: null })
      return true
    }

    const version = this.localVersion
    let attempts = 0
    let conflictRetried = false

    while (attempts < this.maxRetries) {
      try {
        const envelope = await remote.save(record.preferences, this.revision)
        this.revision = envelope.revision

        if (this.localVersion !== version) {
          this.setSyncState({ status: 'pending', error: null })
          this.scheduleSync()
          return true
        }

        const saved = createPreferencesCacheRecord(record.preferences, envelope.revision, {
          updatedAt: envelope.updatedAt,
          pending: false,
          schemaVersion: envelope.schemaVersion,
          cachedAt: this.now(),
        })
        this.cachedRecord = saved
        try {
          await this.preferencesCache.save(saved)
        } catch {
          // Ignore cache failures after a successful remote save.
        }
        this.broadcast(saved)
        this.setSyncState({ status: 'synced', error: null })
        return true
      } catch (error) {
        if (isPreferencesConflictError(error) && !conflictRetried) {
          conflictRetried = true
          try {
            const latest = await remote.load()
            this.revision = latest.revision
            continue
          } catch {
            // Fall through to bounded retry handling.
          }
        }

        attempts += 1
        if (attempts >= this.maxRetries) {
          const message = error instanceof Error ? error.message : 'Preference sync failed'
          this.setSyncState({ status: 'error', error: message })
          return false
        }

        if (this.retryDelayMs > 0) {
          await new Promise((resolve) => setTimeout(resolve, this.retryDelayMs))
        }
      }
    }

    this.setSyncState({ status: 'error', error: 'Preference sync failed' })
    return false
  }

  private broadcast(record: GridPreferencesCacheRecord | null): void {
    if (!this.channel) {
      return
    }
    const message: BroadcastMessage = {
      type: 'preferences',
      sourceId: this.instanceId,
      tableKey: this.tableKey,
      userId: this.userId,
      record,
    }
    try {
      this.channel.postMessage(message)
    } catch {
      // Cross-tab sync is best effort.
    }
  }

  private handleBroadcast(event: MessageEvent): void {
    const message = event.data as BroadcastMessage | null
    if (!message || message.type !== 'preferences') {
      return
    }
    if (
      message.sourceId === this.instanceId
      || message.tableKey !== this.tableKey
      || String(message.userId) !== this.userId
    ) {
      return
    }

    if (message.record === null) {
      this.cachedRecord = null
      this.revision = 0
      this.setSyncState({ status: 'synced', error: null })
      void this.preferencesCache.remove().catch(() => undefined)
      this.onExternalPreferences?.(null, 'broadcast')
      return
    }

    const incoming = message.record
    this.cachedRecord = incoming
    this.revision = incoming.revision
    if (!incoming.pending) {
      this.setSyncState({ status: 'synced', error: null })
    } else {
      this.setSyncState({ status: 'pending', error: null })
    }
    void this.preferencesCache.save(incoming).catch(() => undefined)
    this.onExternalPreferences?.(incoming, 'broadcast')
  }

  dispose(): void {
    this.clearTimer()
    try {
      this.channel?.close?.()
    } catch {
      // Ignore channel close failures.
    }
  }
}
