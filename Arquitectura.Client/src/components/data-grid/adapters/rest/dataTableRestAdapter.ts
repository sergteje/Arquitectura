import { API_BASE } from '@/lib/constants'
import { problemMessage, type ProblemDetails } from '@/lib/problem'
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

function isJsonResponse(response: Response): boolean {
  const contentType = response.headers.get('content-type')
  return contentType !== null && contentType.toLowerCase().includes('json')
}

export class DataTableRestAdapter {
  private readonly baseUrl: string
  private readonly getAccessToken?: () => string | null | Promise<string | null>
  private readonly sessionEpoch?: number

  constructor(options: DataTableRestAdapterOptions = {}) {
    this.baseUrl = (options.baseUrl ?? API_BASE).replace(/\/+$/, '')
    this.getAccessToken = options.getAccessToken
    this.sessionEpoch = options.sessionEpoch
  }

  private async request<T>(
    path: string,
    fallbackMessage: string,
    init: RequestInit = {},
  ): Promise<T> {
    const headers = new Headers(init.headers)
    if (init.body !== undefined && !headers.has('Content-Type')) {
      headers.set('Content-Type', 'application/json')
    }

    const epoch = this.sessionEpoch ?? useAuthStore.getState().sessionEpoch
    const accessToken = await (this.getAccessToken ? this.getAccessToken() : getValidAccessToken(epoch))
    assertCurrentSession(epoch)
    if (accessToken && !headers.has('Authorization')) {
      headers.set('Authorization', `Bearer ${accessToken}`)
    }

    const response = await fetch(`${this.baseUrl}${path}`, {
      ...init,
      headers,
    })

    assertCurrentSession(epoch)
    if (!response.ok) {
      let problem: ProblemDetails | null = null
      if (isJsonResponse(response)) {
        problem = (await response.json().catch(() => null)) as ProblemDetails | null
      }

      assertCurrentSession(epoch)
      throw new GridApiError(problemMessage(problem, fallbackMessage), {
        status: response.status,
        code: problem?.code ?? null,
        errors: problem?.errors ?? null,
        problem,
      })
    }

    if (response.status === 204 || !isJsonResponse(response)) {
      return undefined as T
    }

    const result = await response.json() as T
    assertCurrentSession(epoch)
    return result
  }

  private async requestBlob(
    path: string,
    fallbackMessage: string,
    init: RequestInit = {},
  ): Promise<Blob> {
    const headers = new Headers(init.headers)
    const epoch = this.sessionEpoch ?? useAuthStore.getState().sessionEpoch
    const accessToken = await (this.getAccessToken ? this.getAccessToken() : getValidAccessToken(epoch))
    assertCurrentSession(epoch)
    if (accessToken && !headers.has('Authorization')) {
      headers.set('Authorization', `Bearer ${accessToken}`)
    }

    const response = await fetch(`${this.baseUrl}${path}`, {
      ...init,
      headers,
    })

    assertCurrentSession(epoch)
    if (!response.ok) {
      let problem: ProblemDetails | null = null
      if (isJsonResponse(response)) {
        problem = (await response.json().catch(() => null)) as ProblemDetails | null
      }

      assertCurrentSession(epoch)
      throw new GridApiError(problemMessage(problem, fallbackMessage), {
        status: response.status,
        code: problem?.code ?? null,
        errors: problem?.errors ?? null,
        problem,
      })
    }

    const blob = await response.blob()
    assertCurrentSession(epoch)
    return blob
  }

  private tablePath(tableKey: string, suffix: string): string {
    return `/api/datatable/${encodeURIComponent(tableKey)}${suffix}`
  }

  listDefinitions(options?: GridRequestOptions): Promise<GridDefinitionSummary[]> {
    return this.request<GridDefinitionSummary[]>(
      '/api/datatable',
      'Failed to fetch grid definitions',
      { method: 'GET', signal: options?.signal },
    )
  }

  getDefinition(tableKey: string, options?: GridRequestOptions): Promise<GridDefinition> {
    return this.request<GridDefinition>(
      this.tablePath(tableKey, '/definition'),
      'Failed to fetch grid definition',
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
      'Failed to fetch grid data',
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
      'Failed to fetch grid preferences',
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
      'Failed to save grid preferences',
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
      'Failed to reset grid preferences',
      { method: 'DELETE', signal: options?.signal },
    )
  }

  listViews(tableKey: string, options?: GridRequestOptions): Promise<GridView[]> {
    return this.request<GridView[]>(
      this.tablePath(tableKey, '/views'),
      'Failed to fetch grid views',
      { method: 'GET', signal: options?.signal },
    )
  }

  getView(tableKey: string, id: number, options?: GridRequestOptions): Promise<GridView> {
    return this.request<GridView>(
      this.tablePath(tableKey, `/views/${id}`),
      'Failed to fetch grid view',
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
      'Failed to create grid view',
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
      'Failed to update grid view',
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
      'Failed to delete grid view',
      { method: 'DELETE', signal: options?.signal },
    )
  }

  setDefaultView(tableKey: string, id: number, options?: GridRequestOptions): Promise<GridView> {
    return this.request<GridView>(
      this.tablePath(tableKey, `/views/${id}/default`),
      'Failed to set default grid view',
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
      'Failed to create export',
      {
        method: 'POST',
        body: JSON.stringify(request),
        signal: options?.signal,
      },
    )
  }

  getExportStatus(requestId: string, options?: GridRequestOptions): Promise<GridExportStatus> {
    return this.request<GridExportStatus>(
      `/api/datatable/exports/${encodeURIComponent(requestId)}`,
      'Failed to fetch export status',
      { method: 'GET', signal: options?.signal },
    )
  }

  downloadExport(requestId: string, options?: GridRequestOptions): Promise<Blob> {
    return this.requestBlob(
      `/api/datatable/exports/${encodeURIComponent(requestId)}/download`,
      'Failed to download export',
      { method: 'GET', signal: options?.signal },
    )
  }
}

export const dataTableRestAdapter = new DataTableRestAdapter()
