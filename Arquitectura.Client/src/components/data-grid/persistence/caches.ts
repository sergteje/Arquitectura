import type { GridDefinition, GridPreferences } from '../types/grid'
import type {
  GridDefinitionCacheRecord,
  GridPersistenceProvider,
  GridPreferencesCacheRecord,
} from './types'

function isValidDefinition(value: unknown): value is GridDefinition {
  if (typeof value !== 'object' || value === null) {
    return false
  }
  const candidate = value as Partial<GridDefinition>
  return typeof candidate.tableKey === 'string'
    && typeof candidate.definitionVersion === 'number'
    && Array.isArray(candidate.columns)
}

export class GridDefinitionCache {
  constructor(
    private readonly provider: GridPersistenceProvider<GridDefinitionCacheRecord>,
  ) {}

  async load(): Promise<GridDefinitionCacheRecord | null> {
    try {
      const record = await this.provider.load()
      if (!record || !isValidDefinition(record.definition)) {
        return null
      }
      return record
    } catch {
      return null
    }
  }

  async save(definition: GridDefinition, cachedAt = new Date().toISOString()): Promise<void> {
    await this.provider.save({ definition, cachedAt })
  }

  async remove(): Promise<void> {
    await this.provider.remove()
  }
}

export class GridPreferencesCache {
  constructor(
    private readonly provider: GridPersistenceProvider<GridPreferencesCacheRecord>,
  ) {}

  async load(): Promise<GridPreferencesCacheRecord | null> {
    try {
      const record = await this.provider.load()
      if (!record || typeof record.revision !== 'number' || !record.preferences) {
        return null
      }
      if (!Array.isArray(record.preferences.columns)) {
        return null
      }
      return record
    } catch {
      return null
    }
  }

  async save(record: GridPreferencesCacheRecord): Promise<void> {
    await this.provider.save(record)
  }

  async remove(): Promise<void> {
    await this.provider.remove()
  }
}

export function createPreferencesCacheRecord(
  preferences: GridPreferences,
  revision: number,
  options: {
    updatedAt?: string | null
    pending?: boolean
    schemaVersion?: number
    cachedAt?: string
  } = {},
): GridPreferencesCacheRecord {
  const now = options.cachedAt ?? new Date().toISOString()
  return {
    schemaVersion: options.schemaVersion ?? 1,
    revision,
    updatedAt: options.updatedAt ?? now,
    preferences,
    pending: options.pending ?? false,
    cachedAt: now,
  }
}
