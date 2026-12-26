import { useQuery } from '@tanstack/react-query'
import { runInOrganization } from '@/components/organizations/organizationScope'
import { organizationGrantFingerprint } from './organizationPersistence'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { isCurrentSession, useAuthStore } from '@/stores/authStore'
import type { GridSyncState } from '../core/state'
import type { DataTableRestAdapter } from '../adapters/rest/dataTableRestAdapter'
import { useGridAdapter } from '../hooks/gridHookOptions'
import type { GridDefinition, GridPreferences } from '../types/grid'
import { GridDefinitionCache, GridPreferencesCache } from './caches'
import { createGridPersistenceKeys } from './keys'
import { createLocalStorageProvider } from './providers'
import { createRemotePersistenceProvider } from './remoteProvider'
import { GridPersistenceManager } from './syncManager'
import type {
  GridDefinitionCacheRecord,
  GridPersistenceOption,
  GridPersistenceOptions,
  GridPreferencesCacheRecord,
} from './types'

export interface UseGridPersistenceManagerOptions {
  tableKey: string | null
  definition: GridDefinition | null
  persistence?: GridPersistenceOption
  adapter?: DataTableRestAdapter
}

export interface GridExternalPreferencesEvent {
  record: GridPreferencesCacheRecord | null
  source: 'cache' | 'remote' | 'broadcast'
  version: string
}

export interface GridPersistenceController {
  enabled: boolean
  cachedDefinition: GridDefinition | null
  externalPreferences: GridExternalPreferencesEvent | null
  sync: GridSyncState
  savePreferences: (preferences: GridPreferences) => void
  resetPreferences: () => Promise<void>
  flush: () => Promise<boolean>
}

function resolvePersistenceOptions(
  persistence?: GridPersistenceOption,
): GridPersistenceOptions {
  if (persistence && typeof persistence === 'object') {
    return persistence
  }
  return {}
}

export function useGridPersistenceManager(
  options: UseGridPersistenceManagerOptions,
): GridPersistenceController {
  const { tableKey, definition, persistence, adapter } = options
  const persistenceOptions = resolvePersistenceOptions(persistence)
  const epoch = useAuthStore((state) => state.sessionEpoch)
  const sessionAdapter = useGridAdapter({ adapter })
  const scope = sessionAdapter.organizationScope
  const fingerprint = useQuery({
    queryKey: ['gridScopeFingerprint', scope?.sessionEpoch, scope?.userId, scope?.organizationId, scope?.revision, scope?.permissions],
    enabled: Boolean(scope),
    queryFn: () => scope ? runInOrganization(scope, () => organizationGrantFingerprint(scope.permissions)) : Promise.resolve(null),
    staleTime: Infinity,
    retry: false,
  })
  // Scoped persistence never accepts caller-supplied global storage or remote adapters.
  if (scope && (persistenceOptions.userId !== undefined || persistenceOptions.definitionProvider
    || persistenceOptions.preferencesProvider || persistenceOptions.remoteProvider !== undefined)) {
    throw new Error('Organization grid persistence requires scope-owned providers')
  }
  const authUserId = useAuthStore((state) => state.user?.id ?? null)
  const userId = scope?.userId ?? persistenceOptions.userId ?? authUserId
  const cacheTableKey = tableKey ?? definition?.tableKey ?? null
  const enabled =
    persistence !== false
    && persistenceOptions.enabled !== false
    && userId !== null
    && userId !== undefined
    && cacheTableKey !== null
    && (!scope || !fingerprint.isError)

  const [cachedDefinition, setCachedDefinition] = useState<GridDefinition | null>(null)
  const [externalPreferences, setExternalPreferences] =
    useState<GridExternalPreferencesEvent | null>(null)
  const [sync, setSync] = useState<GridSyncState>({ status: 'synced', error: null })
  const [remoteEnvelope, setRemoteEnvelope] = useState<{
    envelope: Awaited<ReturnType<GridPersistenceManager['loadRemote']>>
    key: string
    manager: GridPersistenceManager
    generation: number
  } | null>(null)
  const reconciledRemoteKeyRef = useRef<string | null>(null)

  const publishExternal = useCallback(
    (
      record: GridPreferencesCacheRecord | null,
      source: GridExternalPreferencesEvent['source'],
    ) => {
      setExternalPreferences((previous) => {
        const sequence = previous ? Number(previous.version.split(':').pop() ?? 0) + 1 : 1
        return {
          record,
          source,
          version: `${source}:${record?.revision ?? 'none'}:${record?.cachedAt ?? 'none'}:${sequence}`,
        }
      })
    },
    [],
  )

  const manager = useMemo(() => {
    if (!enabled || userId === null || userId === undefined || cacheTableKey === null) {
      return null
    }

    // Until fingerprinting completes no scoped cache/provider is instantiated.
    // The enabled flag keeps the grid from starting a duplicate preference request.
    const partition = scope && fingerprint.data
      ? { sessionEpoch: scope.sessionEpoch, grantFingerprint: fingerprint.data }
      : undefined
    if (scope && !partition) return null
    const keys = scope && partition
      ? createGridPersistenceKeys(userId, cacheTableKey, scope.organizationId, partition)
      : createGridPersistenceKeys(userId, cacheTableKey)
    const definitionProvider =
      persistenceOptions.definitionProvider
      ?? createLocalStorageProvider<GridDefinitionCacheRecord>(keys.definitionKey)
    const preferencesProvider =
      persistenceOptions.preferencesProvider
      ?? createLocalStorageProvider<GridPreferencesCacheRecord>(keys.preferencesKey)
    const remoteProvider =
      persistenceOptions.remoteProvider !== undefined
        ? persistenceOptions.remoteProvider
        : tableKey
          ? createRemotePersistenceProvider(sessionAdapter, tableKey)
          : null

    return new GridPersistenceManager({
      tableKey: cacheTableKey,
      userId,
      organizationId: scope?.organizationId,
      organizationPartition: partition,
      definitionCache: new GridDefinitionCache(definitionProvider),
      preferencesCache: new GridPreferencesCache(preferencesProvider),
      remoteProvider,
      debounceMs: persistenceOptions.debounceMs,
      maxRetries: persistenceOptions.maxRetries,
      retryDelayMs: persistenceOptions.retryDelayMs,
      broadcastChannelName: persistenceOptions.broadcastChannelName,
      createBroadcastChannel: persistenceOptions.createBroadcastChannel,
      isSessionCurrent: () => isCurrentSession(epoch) && (!scope || scope.isCurrent()),
      deferChannel: true,
      onSyncStateChange: setSync,
      onExternalPreferences: publishExternal,
    })
  }, [
    sessionAdapter,
    scope,
    fingerprint.data,
    epoch,
    cacheTableKey,
    enabled,
    persistenceOptions.broadcastChannelName,
    persistenceOptions.createBroadcastChannel,
    persistenceOptions.debounceMs,
    persistenceOptions.definitionProvider,
    persistenceOptions.maxRetries,
    persistenceOptions.preferencesProvider,
    persistenceOptions.remoteProvider,
    persistenceOptions.retryDelayMs,
    publishExternal,
    tableKey,
    userId,
  ])

  useEffect(() => {
    if (!manager) {
      return
    }

    let active = true
    manager.activate()
    const generation = manager.getGeneration()
    void (async () => {
      const cached = await manager.loadCached()
      if (!active || !manager.isActive(generation)) {
        return
      }
      setCachedDefinition(cached.definition)
      if (cached.preferencesRecord) {
        publishExternal(cached.preferencesRecord, 'cache')
      }

      try {
        const envelope = await manager.loadRemote()
        if (!active || !manager.isActive(generation) || !envelope) {
          return
        }
        setRemoteEnvelope({
          envelope,
          manager,
          generation,
          key: `${envelope.revision}:${envelope.updatedAt ?? ''}`,
        })
      } catch {
        // Remote failure keeps local cached preferences working.
      }
    })()

    return () => {
      active = false
      manager.dispose()
    }
  }, [manager, publishExternal])

  useEffect(() => {
    if (!manager || !definition) {
      return
    }
    void manager.cacheDefinition(definition)
  }, [definition, manager])

  useEffect(() => {
    if (!manager || !definition || !remoteEnvelope?.envelope || remoteEnvelope.manager !== manager || !manager.isActive(remoteEnvelope.generation)) {
      return
    }

    const key = `${remoteEnvelope.key}:${definition.tableKey}:${definition.definitionVersion}`
    if (reconciledRemoteKeyRef.current === key) {
      return
    }
    reconciledRemoteKeyRef.current = key

    void manager
      .reconcileRemote(remoteEnvelope.envelope, definition, remoteEnvelope.generation)
      .catch(() => undefined)
  }, [definition, manager, remoteEnvelope])

  const savePreferences = useCallback(
    (preferences: GridPreferences) => {
      if (!manager) {
        return
      }
      void manager.savePreferences(preferences).catch(() => undefined)
    },
    [manager],
  )

  const resetPreferences = useCallback(async () => {
    if (!manager) {
      return
    }
    await manager.resetPreferences()
  }, [manager])

  const flush = useCallback(async () => {
    if (!manager) {
      return true
    }
    return manager.flush()
  }, [manager])

  return {
    enabled,
    cachedDefinition,
    externalPreferences,
    sync,
    savePreferences,
    resetPreferences,
    flush,
  }
}
