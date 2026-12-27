import type { OrganizationId } from '@/services/organizationsApi'
import { gridPersistencePrefix, organizationPartitionKey, type OrganizationPersistencePartition } from './keys'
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
  organizationId?: OrganizationId
  organizationPartition?: OrganizationPersistencePartition
  definitionCache: GridDefinitionCache
  preferencesCache: GridPreferencesCache
  remoteProvider?: GridRemotePreferencesProvider | null
  debounceMs?: number
  maxRetries?: number
  retryDelayMs?: number
  broadcastChannelName?: string
  createBroadcastChannel?: (name: string) => BroadcastChannelLike | null
  now?: () => string
  isSessionCurrent?: () => boolean
  deferChannel?: boolean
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
  organizationId?: OrganizationId
  organizationPartition?: string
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
  private readonly organizationId?: OrganizationId
  private readonly organizationPartition?: string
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
  private channel: BroadcastChannelLike | null = null
  private readonly channelName: string
  private readonly channelFactory: (name: string) => BroadcastChannelLike | null
  private readonly isSessionCurrent: () => boolean

  private cachedRecord: GridPreferencesCacheRecord | null = null
  private revision = 0
  private localVersion = 0
  private syncState: GridSyncState = { status: 'synced', error: null }
  private timer: ReturnType<typeof setTimeout> | null = null
  private flushPromise: Promise<boolean> | null = null
  private resetPromise: Promise<void> | null = null
  private cacheWrite: Promise<void> = Promise.resolve()
  private generation = 0
  private disposed = false

  constructor(options: GridPersistenceManagerOptions) {
    this.tableKey = options.tableKey
    this.userId = String(options.userId)
    this.organizationId = options.organizationId
    this.organizationPartition = this.organizationId && options.organizationPartition ? organizationPartitionKey(options.organizationPartition) : undefined
    if (this.organizationId && (!options.isSessionCurrent || !options.organizationPartition)) throw new Error('Organization persistence requires a verified scope lease and partition')
    this.definitionCache = options.definitionCache
    this.preferencesCache = options.preferencesCache
    this.remoteProvider = options.remoteProvider ?? null
    this.debounceMs = options.debounceMs ?? 800
    this.maxRetries = Math.max(1, options.maxRetries ?? 3)
    this.retryDelayMs = options.retryDelayMs ?? 300
    this.now = options.now ?? (() => new Date().toISOString())
    this.onSyncStateChange = options.onSyncStateChange
    this.onExternalPreferences = options.onExternalPreferences

    this.isSessionCurrent = options.isSessionCurrent ?? (() => true)
    this.channelName =
      options.broadcastChannelName
      ?? gridPersistencePrefix(this.userId, this.tableKey, this.organizationId, options.organizationPartition)
    this.channelFactory = options.createBroadcastChannel ?? createDefaultChannel
    if (!options.deferChannel) this.openChannel()
  }

  getGeneration(): number {
    return this.generation
  }

  isActive(generation = this.generation): boolean {
    return !this.disposed && this.isSessionCurrent() && generation === this.generation
  }

  // React StrictMode replays effects; invalidate prior work before reopening the channel.
  activate(): void {
    this.disposed = false
    this.openChannel()
  }

  private openChannel(): void {
    if (!this.isActive() || this.channel) return
    this.channel = this.channelFactory(this.channelName)
    if (this.channel) {
      this.channel.onmessage = (event) => this.handleBroadcast(event)
    }
  }

  getCachedRecord(): GridPreferencesCacheRecord | null {
    return this.isActive() ? this.cachedRecord : null
  }

  getRevision(): number {
    return this.revision
  }

  getSyncState(): GridSyncState {
    return this.syncState
  }

  private setSyncState(next: GridSyncState): void {
    if (!this.isActive()) return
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
    const generation = this.generation
    if (!this.isActive(generation)) return { definition: null, preferencesRecord: null }
    this.openChannel()
    const [definitionRecord, preferencesRecord] = await Promise.all([
      this.definitionCache.load(),
      this.preferencesCache.load(),
    ])
    if (!this.isActive(generation) || this.resetPromise) {
      return { definition: null, preferencesRecord: null }
    }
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
    if (!this.isActive()) return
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
    if (!this.remoteProvider || !this.isActive() || this.resetPromise) return null
    const generation = this.generation
    const envelope = await this.remoteProvider.load()
    if (!this.isActive(generation) || this.resetPromise) return null
    this.revision = envelope.revision
    return envelope
  }

  async reconcileRemote(
    envelope: GridPreferencesEnvelope,
    definition: GridDefinition,
    generation = this.generation,
  ): Promise<GridPreferencesCacheRecord | null> {
    if (!this.isActive(generation) || this.resetPromise) return null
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
      await this.writeCache(record, generation)
      // A newer local/broadcast record can replace this one while the cache write awaits.
      if (!this.isActive(generation) || this.resetPromise || this.cachedRecord !== record) return null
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
      await this.writeCache(record, generation)
      if (!this.isActive(generation) || this.resetPromise || this.cachedRecord !== record) return null
      this.setSyncState({ status: 'synced', error: null })
      this.onExternalPreferences?.(record, 'remote')
      return record
    }

    this.cachedRecord = null
    await this.writeCache(null, generation)
    if (!this.isActive(generation) || this.resetPromise || this.cachedRecord !== null) return null
    this.setSyncState({ status: 'synced', error: null })
    this.onExternalPreferences?.(null, 'remote')
    return null
  }

  async savePreferences(preferences: GridPreferences): Promise<GridPreferencesCacheRecord> {
    if (!this.isActive() || this.resetPromise) throw new DOMException('Preferences inactive', 'AbortError')
    const generation = this.generation
    this.openChannel()
    this.localVersion += 1
    const hasRemote = this.remoteProvider !== null
    const record = createPreferencesCacheRecord(preferences, this.revision, {
      updatedAt: this.now(),
      pending: hasRemote,
      cachedAt: this.now(),
    })
    this.cachedRecord = record
    await this.writeCache(record, generation)
    if (this.organizationId && !this.isActive(generation)) throw new DOMException('Organization preferences inactive', 'AbortError')
    if (!this.isActive(generation) || this.resetPromise || this.cachedRecord !== record) return record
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
    if (!this.isActive()) return
    if (this.resetPromise) return this.resetPromise
    const generation = ++this.generation
    this.localVersion += 1
    this.clearTimer()

    const reset = async () => {
      // Wait for an already transmitted PUT before DELETE. Its response must not
      // trigger a conflict reload, retry, or cache/broadcast update.
      await this.flushPromise
      await this.cacheWrite
      if (!this.isActive(generation)) return
      try {
        await this.remoteProvider?.reset()
      } catch (error) {
        // Preserve the pending record on a failed reset; the caller can retry.
        if (this.isActive(generation)) this.setSyncState({ status: 'error', error: error instanceof Error ? error.message : 'Reset failed' })
        throw error
      }
      if (!this.isActive(generation)) return
      this.cachedRecord = null
      this.revision = 0
      await this.writeCache(null, generation)
      if (!this.isActive(generation)) return
      this.broadcast(null)
      this.setSyncState({ status: 'synced', error: null })
      this.onExternalPreferences?.(null, 'remote')
    }
    this.resetPromise = reset().finally(() => { this.resetPromise = null })
    return this.resetPromise
  }

  private writeCache(record: GridPreferencesCacheRecord | null, generation: number): Promise<void> {
    this.cacheWrite = this.cacheWrite.then(async () => {
      if (!this.isActive(generation)) return
      try {
        if (record) await this.preferencesCache.save(record)
        else await this.preferencesCache.remove()
      } catch {
        // Cache storage is best effort.
      }
    })
    return this.cacheWrite
  }

  private scheduleSync(): void {
    if (!this.remoteProvider || !this.isActive() || this.resetPromise) return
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
    if (!this.isActive() || this.resetPromise) return false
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
    const generation = this.generation
    let attempts = 0
    let conflictRetried = false

    while (attempts < this.maxRetries && this.isActive(generation) && !this.resetPromise) {
      try {
        const envelope = await remote.save(record.preferences, this.revision)
        if (!this.isActive(generation) || this.resetPromise) return false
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
        await this.writeCache(saved, generation)
        if (!this.isActive(generation) || this.resetPromise) return false
        // The PUT succeeded, but a newer local or cross-tab record may now own the sync state.
        if (this.cachedRecord !== saved) return true
        this.broadcast(saved)
        this.setSyncState({ status: 'synced', error: null })
        return true
      } catch (error) {
        if (!this.isActive(generation) || this.resetPromise) return false
        if (isPreferencesConflictError(error) && !conflictRetried) {
          conflictRetried = true
          try {
            const latest = await remote.load()
            if (!this.isActive(generation) || this.resetPromise) return false
            this.revision = latest.revision
            continue
          } catch {
            // Fall through to bounded retry handling.
          }
        }

        if (!this.isActive(generation) || this.resetPromise) return false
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

    if (this.isActive(generation) && !this.resetPromise) this.setSyncState({ status: 'error', error: 'Preference sync failed' })
    return false
  }

  private broadcast(record: GridPreferencesCacheRecord | null): void {
    if (!this.isActive() || !this.channel) return
    const message: BroadcastMessage = {
      type: 'preferences',
      sourceId: this.instanceId,
      tableKey: this.tableKey,
      userId: this.userId,
      ...(this.organizationId ? { organizationId: this.organizationId, organizationPartition: this.organizationPartition } : {}),
      record,
    }
    try {
      this.channel.postMessage(message)
    } catch {
      // Cross-tab sync is best effort.
    }
  }

  private handleBroadcast(event: MessageEvent): void {
    if (!this.isActive() || this.resetPromise) return
    const message = event.data as BroadcastMessage | null
    if (!message || message.type !== 'preferences') {
      return
    }
    if (
      message.sourceId === this.instanceId
      || message.tableKey !== this.tableKey
      || String(message.userId) !== this.userId
      || message.organizationId !== this.organizationId
      || message.organizationPartition !== this.organizationPartition
    ) {
      return
    }

    if (message.record === null) {
      this.generation += 1
      this.clearTimer()
      this.cachedRecord = null
      this.revision = 0
      this.setSyncState({ status: 'synced', error: null })
      void this.writeCache(null, this.generation)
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
    void this.writeCache(incoming, this.generation)
    this.onExternalPreferences?.(incoming, 'broadcast')
  }

  dispose(): void {
    this.disposed = true
    if (this.organizationId) this.cachedRecord = null
    this.generation += 1
    this.clearTimer()
    try {
      this.channel?.close?.()
    } catch {
      // Ignore channel close failures.
    }
    this.channel = null
  }
}
