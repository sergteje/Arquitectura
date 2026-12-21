import { afterEach, describe, expect, it, vi } from 'vitest'
import {
  GridDefinitionCache,
  GridPersistenceManager,
  GridPreferencesCache,
  createDefaultPreferences,
  createPreferencesCacheRecord,
} from '@/components/data-grid/persistence'
import { GridApiError } from '@/components/data-grid/adapters/rest/dataTableRestAdapter'
import type {
  BroadcastChannelLike,
  GridDefinitionCacheRecord,
  GridPreferencesCacheRecord,
  GridRemotePreferencesProvider,
} from '@/components/data-grid/persistence'
import type { GridDefinition, GridPreferences } from '@/components/data-grid/types'
import {
  createFakeBroadcastBus,
  createMemoryProvider,
} from './persistenceTestUtils'

const definition: GridDefinition = {
  tableKey: 'WeatherForecasts',
  title: 'Forecasts',
  description: null,
  definitionVersion: 1,
  defaultPageSize: 20,
  maxPageSize: 100,
  defaultDensity: 'comfortable',
  capabilities: {
    globalSearch: true,
    columnReorder: true,
    columnResize: true,
    columnVisibility: true,
    columnPinning: true,
    selection: true,
    export: true,
  },
  columns: [
    {
      key: 'Id',
      title: 'ID',
      description: null,
      dataType: 'integer',
      renderer: 'number',
      format: null,
      defaultVisible: true,
      order: 1,
      width: 80,
      minWidth: 60,
      maxWidth: 120,
      alignment: null,
      sortable: true,
      filterable: true,
      searchable: false,
      resizable: true,
      reorderable: true,
      pinnable: true,
      alwaysVisible: true,
      filterType: null,
      allowedOperators: ['equals'],
      defaultValue: null,
      metadata: null,
    },
    {
      key: 'Summary',
      title: 'Summary',
      description: null,
      dataType: 'string',
      renderer: 'text',
      format: null,
      defaultVisible: true,
      order: 2,
      width: 160,
      minWidth: 100,
      maxWidth: 300,
      alignment: null,
      sortable: true,
      filterable: true,
      searchable: true,
      resizable: true,
      reorderable: true,
      pinnable: true,
      alwaysVisible: false,
      filterType: null,
      allowedOperators: ['contains'],
      defaultValue: null,
      metadata: null,
    },
  ],
}

function preferences(overrides: Partial<GridPreferences> = {}): GridPreferences {
  return { ...createDefaultPreferences(definition), ...overrides }
}

function createRemoteMock() {
  return {
    load: vi.fn<GridRemotePreferencesProvider['load']>(),
    save: vi.fn<GridRemotePreferencesProvider['save']>(),
    reset: vi.fn<GridRemotePreferencesProvider['reset']>(),
  }
}

function createManager(overrides: {
  remoteProvider?: GridRemotePreferencesProvider | null
  debounceMs?: number
  maxRetries?: number
  retryDelayMs?: number
  definitionRecord?: GridDefinitionCacheRecord | null
  preferencesRecord?: GridPreferencesCacheRecord | null
  createBroadcastChannel?: (name: string) => BroadcastChannelLike | null
} = {}) {
  const definitionProvider = createMemoryProvider<GridDefinitionCacheRecord>(
    overrides.definitionRecord ?? null,
  )
  const preferencesProvider = createMemoryProvider<GridPreferencesCacheRecord>(
    overrides.preferencesRecord ?? null,
  )
  const syncStates: string[] = []
  const externalEvents: string[] = []
  const manager = new GridPersistenceManager({
    tableKey: 'WeatherForecasts',
    userId: 7,
    definitionCache: new GridDefinitionCache(definitionProvider),
    preferencesCache: new GridPreferencesCache(preferencesProvider),
    debounceMs: overrides.debounceMs ?? 0,
    maxRetries: overrides.maxRetries ?? 2,
    retryDelayMs: overrides.retryDelayMs ?? 0,
    remoteProvider: overrides.remoteProvider,
    createBroadcastChannel: overrides.createBroadcastChannel,
    onSyncStateChange: (state) => syncStates.push(state.status),
    onExternalPreferences: (record, source) => externalEvents.push(`${source}:${record?.revision ?? 'none'}`),
  })
  return { manager, definitionProvider, preferencesProvider, syncStates, externalEvents }
}

describe('GridPersistenceManager', () => {
  afterEach(() => {
    vi.useRealTimers()
  })

  it('writes local cache immediately, marks pending and syncs through the remote provider', async () => {
    const remote = createRemoteMock()
    remote.save.mockResolvedValue({
      schemaVersion: 1,
      revision: 2,
      updatedAt: '2026-12-21T10:00:00Z',
      preferences: preferences({ density: 'compact' }),
    })
    const broadcast = createFakeBroadcastBus()
    const { manager, preferencesProvider, syncStates } = createManager({
      remoteProvider: remote,
      createBroadcastChannel: broadcast.factory,
    })

    const saved = await manager.savePreferences(preferences({ density: 'compact' }))
    expect(saved.pending).toBe(true)
    expect(preferencesProvider.value?.pending).toBe(true)
    expect(manager.getSyncState().status).toBe('pending')
    expect(broadcast.channels[0].closed).toBe(false)

    await manager.flush()

    expect(remote.save).toHaveBeenCalledWith(preferences({ density: 'compact' }), 0)
    expect(preferencesProvider.value).toMatchObject({ pending: false, revision: 2 })
    expect(manager.getSyncState()).toEqual({ status: 'synced', error: null })
    expect(manager.getRevision()).toBe(2)
    expect(syncStates).toContain('pending')
    expect(syncStates[syncStates.length - 1]).toBe('synced')
    manager.dispose()
  })

  it('debounces rapid preference writes into one remote save', async () => {
    vi.useFakeTimers()
    const remote = createRemoteMock()
    remote.save.mockResolvedValue({
      schemaVersion: 1,
      revision: 1,
      updatedAt: null,
      preferences: preferences({ density: 'spacious' }),
    })
    const { manager } = createManager({
      remoteProvider: remote,
      debounceMs: 800,
    })

    await manager.savePreferences(preferences({ density: 'compact' }))
    await manager.savePreferences(preferences({ density: 'spacious' }))
    await vi.advanceTimersByTimeAsync(799)
    expect(remote.save).not.toHaveBeenCalled()

    await vi.advanceTimersByTimeAsync(1)
    await manager.flush()
    expect(remote.save).toHaveBeenCalledTimes(1)
    expect(remote.save.mock.calls[0][0].density).toBe('spacious')
    manager.dispose()
  })

  it('retries bounded transient failures and keeps local preferences working', async () => {
    const remote = createRemoteMock()
    remote.save.mockRejectedValue(new Error('offline'))
    const { manager, preferencesProvider } = createManager({
      remoteProvider: remote,
      maxRetries: 2,
    })

    await manager.savePreferences(preferences({ density: 'compact' }))
    const result = await manager.flush()

    expect(result).toBe(false)
    expect(remote.save).toHaveBeenCalledTimes(2)
    expect(manager.getSyncState()).toEqual({ status: 'error', error: 'offline' })
    expect(preferencesProvider.value).toMatchObject({ pending: true, preferences: { density: 'compact' } })
    manager.dispose()
  })

  it('recovers after a transient failure within the retry budget', async () => {
    const remote = createRemoteMock()
    remote.save
      .mockRejectedValueOnce(new Error('offline'))
      .mockResolvedValueOnce({
        schemaVersion: 1,
        revision: 3,
        updatedAt: null,
        preferences: preferences({ density: 'compact' }),
      })
    const { manager } = createManager({ remoteProvider: remote, maxRetries: 2 })

    await manager.savePreferences(preferences({ density: 'compact' }))
    await expect(manager.flush()).resolves.toBe(true)
    expect(remote.save).toHaveBeenCalledTimes(2)
    expect(manager.getSyncState()).toEqual({ status: 'synced', error: null })
    manager.dispose()
  })

  it('handles revision conflicts by refreshing the revision and retrying once', async () => {
    const remote = createRemoteMock()
    remote.save
      .mockRejectedValueOnce(
        new GridApiError('Preferences were modified concurrently.', {
          status: 409,
          code: 'PREFERENCES_CONFLICT',
        }),
      )
      .mockResolvedValueOnce({
        schemaVersion: 1,
        revision: 6,
        updatedAt: null,
        preferences: preferences({ density: 'compact' }),
      })
    remote.load.mockResolvedValue({
      schemaVersion: 1,
      revision: 5,
      updatedAt: null,
      preferences: preferences(),
    })
    const { manager } = createManager({ remoteProvider: remote })

    await manager.savePreferences(preferences({ density: 'compact' }))
    await expect(manager.flush()).resolves.toBe(true)

    expect(remote.load).toHaveBeenCalledTimes(1)
    expect(remote.save).toHaveBeenCalledTimes(2)
    expect(remote.save.mock.calls[0][1]).toBe(0)
    expect(remote.save.mock.calls[1][1]).toBe(5)
    expect(manager.getRevision()).toBe(6)
    expect(manager.getSyncState()).toEqual({ status: 'synced', error: null })
    manager.dispose()
  })

  it('keeps local-only persistence synced when no remote provider exists', async () => {
    const { manager, preferencesProvider } = createManager({ remoteProvider: null })

    const saved = await manager.savePreferences(preferences({ density: 'compact' }))
    expect(saved.pending).toBe(false)
    expect(preferencesProvider.value?.pending).toBe(false)
    expect(manager.getSyncState()).toEqual({ status: 'synced', error: null })
    await expect(manager.flush()).resolves.toBe(true)
    manager.dispose()
  })

  it('resumes pending local changes on load and syncs them with the cached revision', async () => {
    const remote = createRemoteMock()
    remote.save.mockResolvedValue({
      schemaVersion: 1,
      revision: 5,
      updatedAt: null,
      preferences: preferences({ density: 'compact' }),
    })
    const pendingRecord = createPreferencesCacheRecord(preferences({ density: 'compact' }), 4, {
      pending: true,
    })
    const { manager, preferencesProvider } = createManager({
      remoteProvider: remote,
      preferencesRecord: pendingRecord,
    })

    await manager.loadCached()
    expect(manager.getSyncState().status).toBe('pending')
    await manager.flush()

    expect(remote.save).toHaveBeenCalledWith(preferences({ density: 'compact' }), 4)
    expect(preferencesProvider.value).toMatchObject({ pending: false, revision: 5 })
    manager.dispose()
  })

  it('reconciles remote envelopes with the current definition and keeps pending local edits', async () => {
    const remote = createRemoteMock()
    const { manager, preferencesProvider, externalEvents } = createManager({
      remoteProvider: remote,
      debounceMs: 60_000,
    })

    const remoteRecord = await manager.reconcileRemote(
      {
        schemaVersion: 1,
        revision: 3,
        updatedAt: null,
        preferences: {
          columns: [
            { key: 'Removed', visible: true, order: 0 },
            { key: 'Summary', visible: false, order: 1, width: 999, pinned: 'right' },
          ],
          sorting: [{ id: 'Removed', desc: true }, { id: 'Summary', desc: true }],
          density: 'spacious',
          pageSize: 500,
        },
      },
      definition,
    )
    expect(remoteRecord?.preferences.columns.map((column) => column.key)).toEqual(['Summary', 'Id'])
    expect(remoteRecord?.preferences.columns[0].width).toBe(300)
    expect(remoteRecord?.preferences.pageSize).toBe(100)
    expect(remoteRecord?.preferences.sorting).toEqual([{ id: 'Summary', desc: true }])
    expect(preferencesProvider.value?.revision).toBe(3)
    expect(externalEvents).toContain('remote:3')

    await manager.savePreferences(preferences({ density: 'compact' }))
    const localPending = await manager.reconcileRemote(
      {
        schemaVersion: 1,
        revision: 5,
        updatedAt: null,
        preferences: preferences({ density: 'spacious' }),
      },
      definition,
    )
    expect(localPending?.pending).toBe(true)
    expect(localPending?.preferences.density).toBe('compact')
    expect(localPending?.revision).toBe(5)
    expect(manager.getRevision()).toBe(5)
    manager.dispose()
  })

  it('propagates preferences across tabs without loops', async () => {
    const bus = createFakeBroadcastBus()
    const first = createManager({
      remoteProvider: null,
      createBroadcastChannel: bus.factory,
    })
    const second = createManager({
      remoteProvider: null,
      createBroadcastChannel: bus.factory,
    })

    await first.manager.savePreferences(preferences({ density: 'compact' }))
    await Promise.resolve()

    expect(second.preferencesProvider.value?.preferences.density).toBe('compact')
    expect(second.externalEvents).toEqual(['broadcast:0'])

    await second.manager.savePreferences(preferences({ density: 'spacious' }))
    await Promise.resolve()

    expect(first.preferencesProvider.value?.preferences.density).toBe('spacious')
    expect(first.externalEvents).toEqual(['broadcast:0'])
    expect(second.externalEvents).toEqual(['broadcast:0'])

    first.manager.dispose()
    second.manager.dispose()
    expect(bus.channels.every((channel) => channel.closed)).toBe(true)
  })

  it('resets local and remote preferences', async () => {
    const remote = createRemoteMock()
    remote.reset.mockResolvedValue(undefined)
    const { manager, preferencesProvider } = createManager({ remoteProvider: remote })

    await manager.savePreferences(preferences({ density: 'compact' }))
    await manager.resetPreferences()

    expect(remote.reset).toHaveBeenCalledTimes(1)
    expect(preferencesProvider.value).toBeNull()
    expect(manager.getCachedRecord()).toBeNull()
    expect(manager.getSyncState()).toEqual({ status: 'synced', error: null })
    manager.dispose()
  })
})
