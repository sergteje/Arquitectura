import type { OrganizationPersistencePartition } from '@/components/data-grid/persistence/keys'
import type { OrganizationScope } from '@/components/organizations/organizationScope'
import { parseOrganizationId, type OrganizationId } from '@/services/organizationsApi'
import { afterEach, describe, expect, it, vi } from 'vitest'
import {
  GridDefinitionCache,
  GridPersistenceManager,
  GridPreferencesCache,
  createDefaultPreferences,
  createOrganizationGridPersistence,
  organizationGrantFingerprint,
  createPreferencesCacheRecord,
} from '@/components/data-grid/persistence'
import { DataTableRestAdapter, GridApiError } from '@/components/data-grid/adapters/rest/dataTableRestAdapter'
import type {
  BroadcastChannelLike,
  GridDefinitionCacheRecord,
  GridPreferencesCacheRecord,
  GridRemotePreferencesProvider,
} from '@/components/data-grid/persistence'
import { createRemotePersistenceProvider } from '@/components/data-grid/persistence'
import { isCurrentSession, useAuthStore } from '@/stores/authStore'
import type { GridDefinition, GridPreferences, GridPreferencesEnvelope } from '@/components/data-grid/types'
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
  organizationId?: OrganizationId
  organizationPartition?: OrganizationPersistencePartition
  userId?: number
  broadcastChannelName?: string
  remoteProvider?: GridRemotePreferencesProvider | null
  debounceMs?: number
  maxRetries?: number
  retryDelayMs?: number
  isSessionCurrent?: () => boolean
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
    userId: overrides.userId ?? 7,
    organizationId: overrides.organizationId,
    organizationPartition: overrides.organizationPartition,
    broadcastChannelName: overrides.broadcastChannelName,
    definitionCache: new GridDefinitionCache(definitionProvider),
    preferencesCache: new GridPreferencesCache(preferencesProvider),
    debounceMs: overrides.debounceMs ?? 0,
    maxRetries: overrides.maxRetries ?? 2,
    retryDelayMs: overrides.retryDelayMs ?? 0,
    remoteProvider: overrides.remoteProvider,
    isSessionCurrent: overrides.isSessionCurrent,
    createBroadcastChannel: overrides.createBroadcastChannel,
    onSyncStateChange: (state) => syncStates.push(state.status),
    onExternalPreferences: (record, source) => externalEvents.push(`${source}:${record?.revision ?? 'none'}`),
  })
  return { manager, definitionProvider, preferencesProvider, syncStates, externalEvents }
}

describe('GridPersistenceManager', () => {
  afterEach(() => {
    vi.useRealTimers()
    vi.restoreAllMocks()
    useAuthStore.getState().logout()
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

  it('does not publish an obsolete local save after a newer cross-tab edit during the cache write', async () => {
    const bus = createFakeBroadcastBus()
    const first = createManager({ remoteProvider: null, createBroadcastChannel: bus.factory })
    const second = createManager({ remoteProvider: null, createBroadcastChannel: bus.factory })
    const writeStarted = Promise.withResolvers<void>()
    const release = Promise.withResolvers<void>()
    const save = first.preferencesProvider.save.bind(first.preferencesProvider)
    vi.spyOn(first.preferencesProvider, 'save').mockImplementationOnce(async (record) => {
      writeStarted.resolve()
      await release.promise
      await save(record)
    })
    try {
      const older = first.manager.savePreferences(preferences({ density: 'compact' }))
      await writeStarted.promise
      await second.manager.savePreferences(preferences({ density: 'spacious' }))
      expect(first.manager.getCachedRecord()?.preferences.density).toBe('spacious')
      release.resolve()
      await older

      expect(second.manager.getCachedRecord()?.preferences.density).toBe('spacious')
      expect(second.externalEvents).toEqual([])
      await vi.waitFor(() => {
        expect(first.preferencesProvider.value?.preferences.density).toBe('spacious')
        expect(second.preferencesProvider.value?.preferences.density).toBe('spacious')
      })
    } finally {
      release.resolve()
      first.manager.dispose()
      second.manager.dispose()
    }
  })

  it('does not publish an obsolete remote save or synced state after a newer cross-tab pending edit during the cache write', async () => {
    const bus = createFakeBroadcastBus()
    const remote = createRemoteMock()
    const otherRemote = createRemoteMock()
    remote.save.mockResolvedValue({
      schemaVersion: 1,
      revision: 1,
      updatedAt: null,
      preferences: preferences({ density: 'compact' }),
    })
    const first = createManager({ remoteProvider: remote, debounceMs: 60_000, createBroadcastChannel: bus.factory })
    const second = createManager({ remoteProvider: otherRemote, debounceMs: 60_000, createBroadcastChannel: bus.factory })
    const writeStarted = Promise.withResolvers<void>()
    const release = Promise.withResolvers<void>()
    try {
      await first.manager.savePreferences(preferences({ density: 'compact' }))
      const save = first.preferencesProvider.save.bind(first.preferencesProvider)
      vi.spyOn(first.preferencesProvider, 'save').mockImplementationOnce(async (record) => {
        writeStarted.resolve()
        await release.promise
        await save(record)
      })
      const flushing = first.manager.flush()
      await writeStarted.promise
      await second.manager.savePreferences(preferences({ density: 'spacious' }))
      expect(first.manager.getCachedRecord()).toMatchObject({ pending: true, preferences: { density: 'spacious' } })
      release.resolve()
      await expect(flushing).resolves.toBe(true)

      expect(first.manager.getSyncState().status).toBe('pending')
      expect(second.manager.getSyncState().status).toBe('pending')
      expect(second.externalEvents).toEqual(['broadcast:0'])
      await vi.waitFor(() => {
        expect(first.preferencesProvider.value).toMatchObject({ pending: true, preferences: { density: 'spacious' } })
        expect(second.preferencesProvider.value).toMatchObject({ pending: true, preferences: { density: 'spacious' } })
      })
      expect(remote.save).toHaveBeenCalledTimes(1)
      expect(otherRemote.save).not.toHaveBeenCalled()
    } finally {
      release.resolve()
      first.manager.dispose()
      second.manager.dispose()
    }
  })

  it.each(['save', 'flush'] as const)('still schedules the newer local edit after an obsolete %s cache write', async (source) => {
    vi.useFakeTimers()
    const remote = createRemoteMock()
    remote.save.mockImplementation(async (saved, revision) => ({
      schemaVersion: 1, revision: revision + 1, updatedAt: null, preferences: saved,
    }))
    const { manager, preferencesProvider } = createManager({ remoteProvider: remote, debounceMs: 100 })
    const writeStarted = Promise.withResolvers<void>()
    const release = Promise.withResolvers<void>()
    try {
      if (source === 'flush') await manager.savePreferences(preferences({ density: 'compact' }))
      const save = preferencesProvider.save.bind(preferencesProvider)
      vi.spyOn(preferencesProvider, 'save').mockImplementationOnce(async (record) => {
        writeStarted.resolve()
        await release.promise
        await save(record)
      })
      const older = source === 'flush'
        ? manager.flush()
        : manager.savePreferences(preferences({ density: 'compact' }))
      await writeStarted.promise
      const newer = manager.savePreferences(preferences({ density: 'spacious' }))
      release.resolve()
      await Promise.all([older, newer])

      expect(manager.getSyncState().status).toBe('pending')
      expect(preferencesProvider.value).toMatchObject({ pending: true, preferences: { density: 'spacious' } })
      await vi.advanceTimersByTimeAsync(100)
      await manager.flush()
      const expected = source === 'flush'
        ? [['compact', 0], ['spacious', 1]]
        : [['spacious', 0]]
      expect(remote.save.mock.calls.map(([record, revision]) => [record.density, revision])).toEqual(expected)
      expect(preferencesProvider.value).toMatchObject({ pending: false, preferences: { density: 'spacious' } })
      expect(manager.getSyncState().status).toBe('synced')
    } finally {
      release.resolve()
      manager.dispose()
    }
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

  it('scopes preference synchronization by organization and user, even on a shared channel', async () => {
    const bus = createFakeBroadcastBus()
    const north = parseOrganizationId('9007199254740993')!
    const south = parseOrganizationId('9007199254740994')!
    let active = true
    const partition = { sessionEpoch: 1, grantFingerprint: await organizationGrantFingerprint(['requests.read']) }
    const base = { createBroadcastChannel: bus.factory, isSessionCurrent: () => active, organizationPartition: partition }
    const a = createManager({ ...base, organizationId: north })
    const same = createManager({ ...base, organizationId: north })
    const b = createManager({ ...base, organizationId: south })
    const otherUser = createManager({ ...base, organizationId: north, userId: 8 })
    const global = createManager({ ...base, organizationPartition: undefined })
    const otherGrants = createManager({ ...base, organizationId: north, organizationPartition: { ...partition, grantFingerprint: await organizationGrantFingerprint(['documents.read']) } })
    const otherSession = createManager({ ...base, organizationId: north, organizationPartition: { ...partition, sessionEpoch: 2 } })
    expect(new Set(bus.channels.map(channel => channel.name)).size).toBe(6)
    await a.manager.savePreferences(preferences({ density: 'compact' }))
    expect(same.preferencesProvider.value?.preferences.density).toBe('compact')
    expect(b.preferencesProvider.value).toBeNull()
    expect(otherUser.preferencesProvider.value).toBeNull()
    expect(global.preferencesProvider.value).toBeNull()
    expect(otherGrants.preferencesProvider.value).toBeNull()
    expect(otherSession.preferencesProvider.value).toBeNull()

    const sharedA = createManager({ ...base, organizationId: north, broadcastChannelName: 'shared-fixture' })
    const sharedB = createManager({ ...base, organizationId: south, broadcastChannelName: 'shared-fixture' })
    const sharedGrants = createManager({ ...base, organizationId: north, organizationPartition: { ...partition, grantFingerprint: await organizationGrantFingerprint(['documents.read']) }, broadcastChannelName: 'shared-fixture' })
    const sharedSession = createManager({ ...base, organizationId: north, organizationPartition: { ...partition, sessionEpoch: 2 }, broadcastChannelName: 'shared-fixture' })
    await sharedA.manager.savePreferences(preferences({ density: 'spacious' }))
    expect(sharedB.preferencesProvider.value).toBeNull()
    expect(sharedGrants.preferencesProvider.value).toBeNull()
    expect(sharedSession.preferencesProvider.value).toBeNull()
    active = false
    expect(a.manager.getCachedRecord()).toBeNull()
    await expect(a.manager.loadCached()).resolves.toEqual({ definition: null, preferencesRecord: null })
    await expect(a.manager.savePreferences(preferences())).rejects.toMatchObject({ name: 'AbortError' })
    for (const entry of [a, same, b, otherUser, global, otherGrants, otherSession, sharedA, sharedB, sharedGrants, sharedSession]) entry.manager.dispose()
  })

  it('fingerprints sorted effective permissions without storing raw permission text', async () => {
    const first = await organizationGrantFingerprint(['requests.read', 'documents.read', 'requests.read'])
    expect(first).toMatch(/^[a-f0-9]{64}$/)
    expect(await organizationGrantFingerprint(['documents.read', 'requests.read'])).toBe(first)
    expect(await organizationGrantFingerprint(['requests.read'])).not.toBe(first)
  })

  it('scoped remote persistence passes the exact scope/signal and rejects a late response after revocation', async () => {
    const controller = new AbortController()
    const scope: OrganizationScope = {
      organizationId: parseOrganizationId('9007199254740993')!,
      userId: 7, sessionEpoch: 1, revision: 1, permissions: ['requests.read'],
      signal: controller.signal,
      isCurrent: () => !controller.signal.aborted,
      assertCurrent: () => controller.signal.throwIfAborted(),
      invalidateAccess: () => controller.abort(),
    }
    const pending = Promise.withResolvers<GridPreferencesEnvelope>()
    const load = vi.fn((_scope: OrganizationScope, _signal: AbortSignal) => pending.promise)
    const { manager, dispose } = await createOrganizationGridPersistence(scope, 'ScopedFixture', {
      load,
      save: vi.fn(),
      reset: vi.fn(),
    })
    const promise = manager.loadRemote()
    expect(load).toHaveBeenCalledWith(scope, expect.any(AbortSignal))
    controller.abort()
    pending.resolve({ schemaVersion: 1, revision: 3, updatedAt: null, preferences: preferences() })
    await expect(promise).rejects.toMatchObject({ name: 'AbortError' })
    expect(load.mock.calls[0][1].aborted).toBe(true)
    expect(manager.getCachedRecord()).toBeNull()
    dispose()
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
  it.each(['conflict', 'success'] as const)('drains a pending PUT before reset and ignores its %s', async (outcome) => {
    const remote = createRemoteMock()
    const put = Promise.withResolvers<GridPreferencesEnvelope>()
    remote.save.mockReturnValueOnce(put.promise)
    remote.reset.mockResolvedValue(undefined)
    const { manager, preferencesProvider, externalEvents } = createManager({
      remoteProvider: remote,
      preferencesRecord: createPreferencesCacheRecord(preferences(), 5),
      debounceMs: 60_000,
    })
    await manager.loadCached()
    await manager.savePreferences(preferences({ density: 'compact' }))
    const flush = manager.flush()
    expect(remote.save).toHaveBeenCalledWith(preferences({ density: 'compact' }), 5)
    const reset = manager.resetPreferences()
    expect(remote.reset).not.toHaveBeenCalled()
    if (outcome === 'conflict') put.reject(new GridApiError('conflict', { status: 409 }))
    else put.resolve({ schemaVersion: 1, revision: 6, updatedAt: null, preferences: preferences({ density: 'compact' }) })
    await expect(flush).resolves.toBe(false)
    await reset

    expect(remote.load).not.toHaveBeenCalled()
    expect(remote.save).toHaveBeenCalledTimes(1)
    expect(remote.reset).toHaveBeenCalledTimes(1)
    expect(manager.getRevision()).toBe(0)
    expect(manager.getCachedRecord()).toBeNull()
    expect(preferencesProvider.value).toBeNull()
    expect(externalEvents).toEqual(['remote:none'])
    manager.dispose()
  })

  it('ignores a stale remote read that finishes after reset', async () => {
    const remote = createRemoteMock()
    const read = Promise.withResolvers<GridPreferencesEnvelope>()
    remote.load.mockReturnValue(read.promise)
    remote.reset.mockResolvedValue(undefined)
    const { manager } = createManager({ remoteProvider: remote })
    const pending = manager.loadRemote()
    await manager.resetPreferences()
    read.resolve({ schemaVersion: 1, revision: 5, updatedAt: null, preferences: preferences() })
    await expect(pending).resolves.toBeNull()
    expect(manager.getRevision()).toBe(0)
    manager.dispose()
  })

  it('cannot retry an account A preference PUT with account B credentials', async () => {
    const login = (id: number) => useAuthStore.getState().login({
      user: { id, email: 'fixture@example.invalid', firstName: 'Fixture', lastName: 'User' },
      accessToken: 'access-' + id,
      refreshToken: 'refresh-' + id,
      expiresAt: new Date(Date.now() + 3600000).toISOString(),
    })
    login(7)
    const epoch = useAuthStore.getState().sessionEpoch
    const put = Promise.withResolvers<Response>()
    const started = Promise.withResolvers<void>()
    const fetch = vi.spyOn(globalThis, 'fetch').mockImplementation(() => {
      started.resolve()
      return put.promise
    })
    const adapter = new DataTableRestAdapter({ sessionEpoch: epoch })
    const { manager, preferencesProvider } = createManager({
      remoteProvider: createRemotePersistenceProvider(adapter, definition.tableKey),
      isSessionCurrent: () => isCurrentSession(epoch),
      debounceMs: 60_000,
      maxRetries: 3,
    })
    await manager.savePreferences(preferences({ density: 'compact' }))
    const flush = manager.flush()
    await started.promise
    expect(new Headers(fetch.mock.calls[0][1]?.headers).get('Authorization')).toBe('Bearer access-7')
    // Account changes before React has even disposed the old component.
    useAuthStore.getState().logout()
    login(8)
    put.resolve(new Response(null, { status: 409 }))
    await expect(flush).resolves.toBe(false)
    expect(fetch).toHaveBeenCalledTimes(1)
    expect(preferencesProvider.value).toMatchObject({ pending: true })
    await expect(adapter.getPreferences(definition.tableKey)).rejects.toMatchObject({ name: 'AbortError' })
    expect(fetch).toHaveBeenCalledTimes(1)
    manager.dispose()
  })

  it('stops conflict recovery and retry after disposal', async () => {
    const remote = createRemoteMock()
    const put = Promise.withResolvers<GridPreferencesEnvelope>()
    remote.save.mockReturnValue(put.promise)
    const { manager } = createManager({ remoteProvider: remote, debounceMs: 60_000 })
    await manager.savePreferences(preferences())
    const flush = manager.flush()
    manager.dispose()
    put.reject(new GridApiError('conflict', { status: 409 }))
    await expect(flush).resolves.toBe(false)
    expect(remote.load).not.toHaveBeenCalled()
    expect(remote.save).toHaveBeenCalledTimes(1)
  })

})
