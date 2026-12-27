import { runInOrganization, type OrganizationScope } from '@/components/organizations/organizationScope'
import { t } from '@/lib/uiText'
import { API_BASE } from '@/lib/constants'
import { problemMessage, type ProblemDetails } from '@/lib/problem'
import { isJsonResponse, sessionTransport } from '@/shared/api/sessionTransport'
import { assertCurrentSession, getValidAccessToken, useAuthStore } from '@/stores/authStore'
import type {
  GridDataResponse,
  GridDefinition,
  GridDefinitionSummary,
  GridExportRequest,
  GridExportResponse,
  GridExportStatus,
  GridPreferencesEnvelope,
  GridQueryRequest,
  GridRow,
  GridView,
  SaveGridViewRequest,
  SaveGridPreferencesRequest,
} from '../../types/grid'

export interface GridRequestOptions {
  signal?: AbortSignal
}

export interface DataTableRestAdapterOptions {
  baseUrl?: string
  getAccessToken?: () => string | null
  sessionEpoch?: number
  organizationScope?: OrganizationScope
}

export interface GridApiErrorOptions {
  status?: number | null
  code?: string | null
  errors?: Record<string, string[]> | null
  problem?: ProblemDetails | null
}

export class GridApiError extends Error {
  readonly status: number | null
  readonly code: string | null
  readonly errors: Record<string, string[]> | null
  readonly problem: ProblemDetails | null

  constructor(message: string, options: GridApiErrorOptions = {}) {
    super(message)
    this.name = 'GridApiError'
    this.status = options.status ?? null
    this.code = options.code ?? null
    this.errors = options.errors ?? null
    this.problem = options.problem ?? null
  }
}

export class DataTableRestAdapter {
  private readonly baseUrl: string
  private readonly getAccessToken?: () => string | null | Promise<string | null>
  private readonly sessionEpoch?: number
  readonly organizationScope?: OrganizationScope

  constructor(options: DataTableRestAdapterOptions = {}) {
    this.baseUrl = (options.baseUrl ?? API_BASE).replace(/\/+$/, '')
    this.getAccessToken = options.getAccessToken
    this.organizationScope = options.organizationScope
    this.sessionEpoch = options.organizationScope?.sessionEpoch ?? options.sessionEpoch
  }

  private request<T>(path: string, fallbackMessage: string, init: RequestInit = {}): Promise<T> {
    const headers = new Headers(init.headers)
    if (init.body !== undefined && !headers.has('Content-Type')) {
      headers.set('Content-Type', 'application/json')
    }
    return this.requestResponse(path, fallbackMessage, response =>
      response.status === 204 || !isJsonResponse(response) ? undefined as T : response.json() as Promise<T>,
      { ...init, headers })
  }

  private requestBlob(path: string, fallbackMessage: string, init: RequestInit = {}): Promise<Blob> {
    return this.requestResponse(path, fallbackMessage, response => response.blob(), init)
  }

  private requestResponse<T>(path: string, fallbackMessage: string, read: (response: Response) => T | Promise<T>, init: RequestInit): Promise<T> {
    const scope = this.organizationScope
    const load = async (signal?: AbortSignal | null) => {
      const epoch = this.sessionEpoch ?? useAuthStore.getState().sessionEpoch
      const transport = sessionTransport({
        getAccessToken: () => this.getAccessToken ? this.getAccessToken() : getValidAccessToken(epoch),
        assertCurrent: () => assertCurrentSession(epoch),
      }, signal)
      try {
        const result = await transport.request(`${this.baseUrl}${path}`, scope ? { ...init, cache: 'no-store' } : init,
          { authorization: 'optional', jsonProblemOnly: true })
        transport.assertActive()
        if (!result.ok) {
          const { status, problem } = result
          // The existing grid/query API rejects HTTP failures at this compatibility boundary.
          throw new GridApiError(problemMessage(problem, fallbackMessage), {
            status, code: problem?.code ?? null, errors: problem?.errors ?? null, problem,
          })
        }
        return await read(result.value)
      } finally {
        // Unlike scoped grids, the global adapter has no outer lease assertion.
        transport.assertActive()
      }
    }
    return scope ? runInOrganization(scope, load, init.signal ?? undefined) : load(init.signal)
  }

  private get dataTablePath() {
    return this.organizationScope
      ? `/api/organizations/${encodeURIComponent(this.organizationScope.organizationId)}/datatable`
      : '/api/datatable'
  }

  private tablePath(tableKey: string, suffix: string): string {
    return `${this.dataTablePath}/${encodeURIComponent(tableKey)}${suffix}`
  }

  listDefinitions(options?: GridRequestOptions): Promise<GridDefinitionSummary[]> {
    return this.request<GridDefinitionSummary[]>(
      this.dataTablePath,
      t('api.gridDefinitions'),
      { method: 'GET', signal: options?.signal },
    )
  }

  getDefinition(tableKey: string, options?: GridRequestOptions): Promise<GridDefinition> {
    return this.request<GridDefinition>(
      this.tablePath(tableKey, '/definition'),
      t('api.gridDefinition'),
      { method: 'GET', signal: options?.signal },
    )
  }

  getData<TData extends GridRow = GridRow>(
    tableKey: string,
    request: GridQueryRequest,
    options?: GridRequestOptions,
  ): Promise<GridDataResponse<TData>> {
    return this.request<GridDataResponse<TData>>(
      this.tablePath(tableKey, '/data'),
      t('api.gridData'),
      {
        method: 'POST',
        body: JSON.stringify(request),
        signal: options?.signal,
      },
    )
  }

  getPreferences(tableKey: string, options?: GridRequestOptions): Promise<GridPreferencesEnvelope> {
    return this.request<GridPreferencesEnvelope>(
      this.tablePath(tableKey, '/preferences'),
      t('api.gridPreferences'),
      { method: 'GET', signal: options?.signal },
    )
  }

  savePreferences(
    tableKey: string,
    request: SaveGridPreferencesRequest,
    options?: GridRequestOptions,
  ): Promise<GridPreferencesEnvelope> {
    return this.request<GridPreferencesEnvelope>(
      this.tablePath(tableKey, '/preferences'),
      t('api.savePreferences'),
      {
        method: 'PUT',
        body: JSON.stringify(request),
        signal: options?.signal,
      },
    )
  }

  resetPreferences(tableKey: string, options?: GridRequestOptions): Promise<void> {
    return this.request<void>(
      this.tablePath(tableKey, '/preferences'),
      t('api.resetPreferences'),
      { method: 'DELETE', signal: options?.signal },
    )
  }

  listViews(tableKey: string, options?: GridRequestOptions): Promise<GridView[]> {
    return this.request<GridView[]>(
      this.tablePath(tableKey, '/views'),
      t('api.gridViews'),
      { method: 'GET', signal: options?.signal },
    )
  }

  getView(tableKey: string, id: number, options?: GridRequestOptions): Promise<GridView> {
    return this.request<GridView>(
      this.tablePath(tableKey, `/views/${id}`),
      t('api.gridView'),
      { method: 'GET', signal: options?.signal },
    )
  }

  createView(
    tableKey: string,
    request: SaveGridViewRequest,
    options?: GridRequestOptions,
  ): Promise<GridView> {
    return this.request<GridView>(
      this.tablePath(tableKey, '/views'),
      t('api.createGridView'),
      {
        method: 'POST',
        body: JSON.stringify(request),
        signal: options?.signal,
      },
    )
  }

  updateView(
    tableKey: string,
    id: number,
    request: SaveGridViewRequest,
    options?: GridRequestOptions,
  ): Promise<GridView> {
    return this.request<GridView>(
      this.tablePath(tableKey, `/views/${id}`),
      t('api.updateGridView'),
      {
        method: 'PUT',
        body: JSON.stringify(request),
        signal: options?.signal,
      },
    )
  }

  deleteView(tableKey: string, id: number, options?: GridRequestOptions): Promise<void> {
    return this.request<void>(
      this.tablePath(tableKey, `/views/${id}`),
      t('api.deleteGridView'),
      { method: 'DELETE', signal: options?.signal },
    )
  }

  setDefaultView(tableKey: string, id: number, options?: GridRequestOptions): Promise<GridView> {
    return this.request<GridView>(
      this.tablePath(tableKey, `/views/${id}/default`),
      t('api.defaultGridView'),
      { method: 'PUT', signal: options?.signal },
    )
  }

  createExport(
    tableKey: string,
    request: GridExportRequest,
    options?: GridRequestOptions,
  ): Promise<GridExportResponse> {
    return this.request<GridExportResponse>(
      this.tablePath(tableKey, '/export'),
      t('api.createExport'),
      {
        method: 'POST',
        body: JSON.stringify(request),
        signal: options?.signal,
      },
    )
  }

  getExportStatus(requestId: string, options?: GridRequestOptions): Promise<GridExportStatus> {
    return this.request<GridExportStatus>(
      `${this.dataTablePath}/exports/${encodeURIComponent(requestId)}`,
      t('api.exportStatus'),
      { method: 'GET', signal: options?.signal },
    )
  }

  downloadExport(requestId: string, options?: GridRequestOptions): Promise<Blob> {
    return this.requestBlob(
      `${this.dataTablePath}/exports/${encodeURIComponent(requestId)}/download`,
      t('api.downloadExport'),
      { method: 'GET', signal: options?.signal },
    )
  }
}

export const dataTableRestAdapter = new DataTableRestAdapter()
