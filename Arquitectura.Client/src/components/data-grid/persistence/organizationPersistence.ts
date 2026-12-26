import { runInOrganization, type OrganizationScope } from '@/components/organizations/organizationScope'
import { createGridPersistenceKeys } from './keys'
import { GridDefinitionCache, GridPreferencesCache } from './caches'
import { createLocalStorageProvider } from './providers'
import { GridPersistenceManager } from './syncManager'
import type { GridDefinitionCacheRecord, GridPreferencesCacheRecord } from './types'
import type { GridPreferences, GridPreferencesEnvelope } from '../types/grid'

export interface OrganizationGridRemotePreferences {
  load: (scope: OrganizationScope, signal: AbortSignal) => Promise<GridPreferencesEnvelope>
  save: (scope: OrganizationScope, preferences: GridPreferences, revision: number, signal: AbortSignal) => Promise<GridPreferencesEnvelope>
  reset: (scope: OrganizationScope, signal: AbortSignal) => Promise<void>
}

/** Deterministic cache identity; do not persist permission text, tokens or grants. */
export async function organizationGrantFingerprint(permissions: readonly string[]): Promise<string> {
  const canonical = JSON.stringify([...new Set(permissions)].sort())
  const hash = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(canonical))
  return Array.from(new Uint8Array(hash), value => value.toString(16).padStart(2, '0')).join('')
}

/**
 * Future organization tables must supply their own server-authorized remote provider.
 * Omitting it allows isolated local preferences only, never falls back to a global API.
 */
export async function createOrganizationGridPersistence(
  scope: OrganizationScope,
  tableKey: string,
  remoteProvider: OrganizationGridRemotePreferences | null = null,
) {
  scope.assertCurrent()
  const partition = { sessionEpoch: scope.sessionEpoch, grantFingerprint: await organizationGrantFingerprint(scope.permissions) }
  scope.assertCurrent()
  const keys = createGridPersistenceKeys(scope.userId, tableKey, scope.organizationId, partition)
  const manager = new GridPersistenceManager({
    tableKey,
    userId: scope.userId,
    organizationId: scope.organizationId,
    organizationPartition: partition,
    definitionCache: new GridDefinitionCache(createLocalStorageProvider<GridDefinitionCacheRecord>(keys.definitionKey)),
    preferencesCache: new GridPreferencesCache(createLocalStorageProvider<GridPreferencesCacheRecord>(keys.preferencesKey)),
    remoteProvider: remoteProvider ? {
      load: () => runInOrganization(scope, signal => remoteProvider.load(scope, signal)),
      save: (preferences, revision) => runInOrganization(scope, signal => remoteProvider.save(scope, preferences, revision, signal)),
      reset: () => runInOrganization(scope, signal => remoteProvider.reset(scope, signal)),
    } : null,
    isSessionCurrent: scope.isCurrent,
  })
  // Even consumers retaining a manager across a scope switch cannot complete work
  // or receive cross-tab messages from the old scope.
  const dispose = () => manager.dispose()
  scope.signal.addEventListener('abort', dispose, { once: true })
  return {
    manager,
    dispose: () => { scope.signal.removeEventListener('abort', dispose); dispose() },
  }
}
