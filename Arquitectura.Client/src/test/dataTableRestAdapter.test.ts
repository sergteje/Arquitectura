import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import {
  DataTableRestAdapter,
  GridApiError,
} from '@/components/data-grid/adapters/rest/dataTableRestAdapter'
import type { GridDefinition, GridPreferences } from '@/components/data-grid/types'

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
  columns: [],
}

const preferences: GridPreferences = {
  columns: [],
  sorting: [],
  density: 'comfortable',
  pageSize: 20,
}

const originalFetch = globalThis.fetch
const fetchMock = vi.fn()

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  })
}

describe('DataTableRestAdapter', () => {
  beforeEach(() => {
    fetchMock.mockReset()
    vi.stubGlobal('fetch', fetchMock)
  })

  afterEach(() => {
    vi.stubGlobal('fetch', originalFetch)
  })

  function adapter() {
    return new DataTableRestAdapter({
      baseUrl: 'http://api.test/',
      getAccessToken: () => 'token-1',
    })
  }

  it('fetches the definition with bearer auth and abort signal', async () => {
    fetchMock.mockResolvedValue(jsonResponse(definition))
    const controller = new AbortController()

    const result = await adapter().getDefinition('WeatherForecasts', { signal: controller.signal })

    expect(result).toEqual(definition)
    expect(fetchMock).toHaveBeenCalledTimes(1)
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(url).toBe('http://api.test/api/datatable/WeatherForecasts/definition')
    expect(init.method).toBe('GET')
    expect(init.signal).toBe(controller.signal)
    expect(new Headers(init.headers).get('Authorization')).toBe('Bearer token-1')
  })

  it('posts grid query requests as JSON', async () => {
    const response = {
      items: [{ Id: 1 }],
      page: 1,
      pageSize: 20,
      totalCount: 1,
      totalPages: 1,
      hasNextPage: false,
      hasPreviousPage: false,
    }
    fetchMock.mockResolvedValue(jsonResponse(response))
    const request = {
      page: 1,
      pageSize: 20,
      search: 'sun',
      sorting: [{ id: 'Date', desc: true }],
      filters: [{ id: 'Summary', operator: 'contains', value: 'sun' }],
    }

    const result = await adapter().getData('WeatherForecasts', request)

    expect(result).toEqual(response)
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(url).toBe('http://api.test/api/datatable/WeatherForecasts/data')
    expect(init.method).toBe('POST')
    expect(new Headers(init.headers).get('Content-Type')).toBe('application/json')
    expect(JSON.parse(init.body as string)).toEqual(request)
  })

  it('reads and saves preferences and handles 204 responses', async () => {
    fetchMock.mockResolvedValueOnce(
      jsonResponse({ schemaVersion: 1, revision: 2, updatedAt: null, preferences }),
    )
    const loaded = await adapter().getPreferences('WeatherForecasts')
    expect(loaded.revision).toBe(2)

    fetchMock.mockResolvedValueOnce(
      jsonResponse({ schemaVersion: 1, revision: 3, updatedAt: null, preferences }),
    )
    await adapter().savePreferences('WeatherForecasts', {
      schemaVersion: 1,
      expectedRevision: 2,
      preferences,
    })
    const [putUrl, putInit] = fetchMock.mock.calls[1] as [string, RequestInit]
    expect(putUrl).toBe('http://api.test/api/datatable/WeatherForecasts/preferences')
    expect(putInit.method).toBe('PUT')
    expect(JSON.parse(putInit.body as string).expectedRevision).toBe(2)

    fetchMock.mockResolvedValueOnce(new Response(null, { status: 204 }))
    await expect(adapter().resetPreferences('WeatherForecasts')).resolves.toBeUndefined()
    const [deleteUrl, deleteInit] = fetchMock.mock.calls[2] as [string, RequestInit]
    expect(deleteUrl).toBe('http://api.test/api/datatable/WeatherForecasts/preferences')
    expect(deleteInit.method).toBe('DELETE')
  })

  it('calls view endpoints with the expected methods and paths', async () => {
    const view = {
      id: 4,
      tableKey: 'WeatherForecasts',
      name: 'Warm',
      description: null,
      configuration: { schemaVersion: 1 },
      isDefault: false,
      isShared: false,
      isOwner: true,
      createdAt: null,
      updatedAt: null,
    }
    fetchMock
      .mockResolvedValueOnce(jsonResponse([view]))
      .mockResolvedValueOnce(jsonResponse(view))
      .mockResolvedValueOnce(jsonResponse(view, 201))
      .mockResolvedValueOnce(jsonResponse(view))
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
      .mockResolvedValueOnce(jsonResponse({ ...view, isDefault: true }))

    const client = adapter()
    await client.listViews('WeatherForecasts')
    await client.getView('WeatherForecasts', 4)
    await client.createView('WeatherForecasts', { name: 'Warm', configuration: { schemaVersion: 1 } })
    await client.updateView('WeatherForecasts', 4, { name: 'Warm 2' })
    await client.deleteView('WeatherForecasts', 4)
    const defaultView = await client.setDefaultView('WeatherForecasts', 4)

    expect(defaultView.isDefault).toBe(true)
    expect(fetchMock.mock.calls.map((call) => `${(call[1] as RequestInit).method} ${call[0]}`)).toEqual([
      'GET http://api.test/api/datatable/WeatherForecasts/views',
      'GET http://api.test/api/datatable/WeatherForecasts/views/4',
      'POST http://api.test/api/datatable/WeatherForecasts/views',
      'PUT http://api.test/api/datatable/WeatherForecasts/views/4',
      'DELETE http://api.test/api/datatable/WeatherForecasts/views/4',
      'PUT http://api.test/api/datatable/WeatherForecasts/views/4/default',
    ])
  })

  it('creates exports and reads their status', async () => {
    fetchMock
      .mockResolvedValueOnce(jsonResponse({ requestId: 'abc', message: 'Export started' }, 202))
      .mockResolvedValueOnce(
        jsonResponse({
          requestId: 'abc',
          status: 'Completed',
          fileName: 'f.csv',
          downloadUrl: null,
          error: null,
        }),
      )

    const client = adapter()
    const created = await client.createExport('WeatherForecasts', {
      page: 1,
      pageSize: 20,
      search: null,
      sorting: [],
      filters: [],
      allFiltered: true,
    })
    const status = await client.getExportStatus('abc')

    expect(created.requestId).toBe('abc')
    expect(status.status).toBe('Completed')
    expect(fetchMock.mock.calls[1][0]).toBe('http://api.test/api/datatable/exports/abc')
  })

  it('downloads the export CSV with bearer auth', async () => {
    const blob = new Blob(['ID\n1\n'], { type: 'text/csv' })
    fetchMock.mockResolvedValue(new Response(blob, {
      status: 200,
      headers: { 'content-type': 'text/csv' },
    }))

    const result = await adapter().downloadExport('req-1')

    expect(result).toBeInstanceOf(Blob)
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(url).toBe('http://api.test/api/datatable/exports/req-1/download')
    expect(init.method).toBe('GET')
    expect(new Headers(init.headers).get('Authorization')).toBe('Bearer token-1')
  })

  it('maps problem details into GridApiError', async () => {
    fetchMock.mockResolvedValue(
      jsonResponse(
        {
          title: 'Conflict',
          status: 409,
          detail: 'Preferences were modified concurrently.',
          code: 'PREFERENCES_CONFLICT',
          errors: { currentRevision: ['2'] },
        },
        409,
      ),
    )

    const error = await adapter()
      .savePreferences('WeatherForecasts', {
        schemaVersion: 1,
        expectedRevision: 1,
        preferences,
      })
      .catch((caught: unknown) => caught)

    expect(error).toBeInstanceOf(GridApiError)
    const apiError = error as GridApiError
    expect(apiError.status).toBe(409)
    expect(apiError.code).toBe('PREFERENCES_CONFLICT')
    expect(apiError.message).toBe('Las preferencias se modificaron simultáneamente.')
    expect(apiError.errors).toEqual({ currentRevision: ['2'] })
  })

  it('uses the fallback message when the error body is not JSON', async () => {
    fetchMock.mockResolvedValue(new Response('not json', { status: 500 }))

    const error = await adapter()
      .getDefinition('WeatherForecasts')
      .catch((caught: unknown) => caught)

    expect(error).toBeInstanceOf(GridApiError)
    expect((error as GridApiError).message).toBe('No se pudo obtener la definición de la tabla')
    expect((error as GridApiError).status).toBe(500)
  })
})
