import type { GridSyncState } from '../core/state'
import type {
  GridDefinition,
  GridPreferences,
  GridPreferencesEnvelope,
  GridView,
  SaveGridViewRequest,
} from '../types/grid'

export interface GridPersistenceProvider<T> {
  load: () => Promise<T | null>
  save: (value: T) => Promise<void>
  remove: () => Promise<void>
}

export interface GridDefinitionCacheRecord {
  definition: GridDefinition
  cachedAt: string
}

export interface GridPreferencesCacheRecord {
  schemaVersion: number
  revision: number
  updatedAt: string | null
  preferences: GridPreferences
  pending: boolean
  cachedAt: string
}

export interface GridPersistenceKeys {
  definitionKey: string
  preferencesKey: string
}

export interface GridRemotePreferencesProvider {
  load: () => Promise<GridPreferencesEnvelope>
  save: (
    preferences: GridPreferences,
    expectedRevision: number,
  ) => Promise<GridPreferencesEnvelope>
  reset: () => Promise<void>
}

export interface GridRemoteViewsProvider {
  listViews: () => Promise<GridView[]>
  getView: (id: number) => Promise<GridView>
  createView: (request: SaveGridViewRequest) => Promise<GridView>
  updateView: (id: number, request: SaveGridViewRequest) => Promise<GridView>
  deleteView: (id: number) => Promise<void>
  setDefaultView: (id: number) => Promise<GridView>
}

export interface GridRemotePersistence
  extends GridRemotePreferencesProvider,
    GridRemoteViewsProvider {}

export interface BroadcastChannelLike {
  postMessage: (message: unknown) => void
  close?: () => void
  onmessage: ((event: MessageEvent) => void) | null
}

export interface GridPersistenceOptions {
  enabled?: boolean
  userId?: number | null
  debounceMs?: number
  maxRetries?: number
  retryDelayMs?: number
  definitionProvider?: GridPersistenceProvider<GridDefinitionCacheRecord>
  preferencesProvider?: GridPersistenceProvider<GridPreferencesCacheRecord>
  remoteProvider?: GridRemotePreferencesProvider | null
  broadcastChannelName?: string
  createBroadcastChannel?: (name: string) => BroadcastChannelLike | null
}

export type GridPersistenceOption = boolean | GridPersistenceOptions

export interface GridSyncSnapshot {
  sync: GridSyncState
}
