import type { DataTableRestAdapter } from '../adapters/rest/dataTableRestAdapter'
import { GridApiError } from '../adapters/rest/dataTableRestAdapter'
import type {
  GridPreferences,
  GridPreferencesEnvelope,
  GridView,
  SaveGridViewRequest,
} from '../types/grid'
import type { GridRemotePersistence } from './types'

export function isPreferencesConflictError(error: unknown): boolean {
  if (error instanceof GridApiError) {
    return error.status === 409 || error.code === 'PREFERENCES_CONFLICT'
  }

  if (typeof error === 'object' && error !== null) {
    const candidate = error as { status?: number; code?: string }
    return candidate.status === 409 || candidate.code === 'PREFERENCES_CONFLICT'
  }

  return false
}

export class GridRemotePersistenceProvider implements GridRemotePersistence {
  constructor(
    private readonly adapter: DataTableRestAdapter,
    private readonly tableKey: string,
  ) {}

  load(): Promise<GridPreferencesEnvelope> {
    return this.adapter.getPreferences(this.tableKey)
  }

  save(
    preferences: GridPreferences,
    expectedRevision: number,
  ): Promise<GridPreferencesEnvelope> {
    return this.adapter.savePreferences(this.tableKey, {
      schemaVersion: 1,
      expectedRevision,
      preferences,
    })
  }

  reset(): Promise<void> {
    return this.adapter.resetPreferences(this.tableKey)
  }

  listViews(): Promise<GridView[]> {
    return this.adapter.listViews(this.tableKey)
  }

  getView(id: number): Promise<GridView> {
    return this.adapter.getView(this.tableKey, id)
  }

  createView(request: SaveGridViewRequest): Promise<GridView> {
    return this.adapter.createView(this.tableKey, request)
  }

  updateView(id: number, request: SaveGridViewRequest): Promise<GridView> {
    return this.adapter.updateView(this.tableKey, id, request)
  }

  deleteView(id: number): Promise<void> {
    return this.adapter.deleteView(this.tableKey, id)
  }

  setDefaultView(id: number): Promise<GridView> {
    return this.adapter.setDefaultView(this.tableKey, id)
  }
}

export function createRemotePersistenceProvider(
  adapter: DataTableRestAdapter,
  tableKey: string,
): GridRemotePersistenceProvider {
  return new GridRemotePersistenceProvider(adapter, tableKey)
}
