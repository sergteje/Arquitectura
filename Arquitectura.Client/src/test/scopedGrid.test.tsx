import { act, cleanup, renderHook, waitFor } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import type { ReactNode } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { OrganizationScopeContext, type OrganizationScope } from '@/components/organizations/organizationScope'
import { DataTableRestAdapter, GridApiError } from '@/components/data-grid/adapters/rest/dataTableRestAdapter'
import { gridQueryKeys, scopeGridFilters, scopeGridKey } from '@/components/data-grid/adapters/query/gridQueryKeys'
import { useGridAdapter } from '@/components/data-grid/hooks/gridHookOptions'
import { useGridData } from '@/components/data-grid/hooks'
import { createGridPersistenceKeys, createDefaultPreferences, organizationGrantFingerprint, useGridPersistenceManager } from '@/components/data-grid/persistence'
import { createRowIdGetter, resolveSelectedExportIdentity, resolveSelectedExportKey } from '@/components/data-grid/engine/selectionEngine'
import { buildSelectedExport } from '@/components/data-grid/components/export/selectedExport'
import type { GridDataResponse, GridDefinition, GridQueryRequest } from '@/components/data-grid/types'
import { parseOrganizationId } from '@/services/organizationsApi'
import { isCurrentSession, useAuthStore } from '@/stores/authStore'
import { setUiLocale } from '@/lib/uiText'
import { localizeGridDefinition } from '@/components/data-grid/utils/localizeDefinition'
import { createMemoryStorage } from './persistenceTestUtils'

const north = parseOrganizationId('9007199254740993')!
const south = parseOrganizationId('9007199254740994')!
const firstId = '9007199254740993'
const secondId = '9007199254740994'
const request: GridQueryRequest = { page: 1, pageSize: 10, filters: [], sorting: [], search: null }
const definition: GridDefinition = {
  tableKey: 'LabRequests', title: 'Solicitudes de laboratorio', description: 'Solicitudes ficticias de la organización',
  definitionVersion: 1, defaultPageSize: 20, maxPageSize: 100, defaultDensity: 'comfortable',
  capabilities: { globalSearch: true, columnReorder: true, columnResize: true, columnVisibility: true,
    columnPinning: true, selection: true, export: true },
  columns: [{
    key: 'Id', title: 'ID', description: null, dataType: 'string', renderer: 'text', format: null,
    defaultVisible: true, order: 1, width: 140, minWidth: 100, maxWidth: 200, alignment: 'left',
    sortable: true, filterable: true, searchable: false, resizable: true, reorderable: true, pinnable: true,
    alwaysVisible: true, filterType: null, allowedOperators: ['equals', 'in'], defaultValue: null,
    metadata: { selectedExportKey: true, selectedExportIdentity: 'int64String' },
  }, {
    key: 'State', title: 'Estado', description: null, dataType: 'status', renderer: 'text', format: null,
    defaultVisible: true, order: 2, width: 140, minWidth: 100, maxWidth: 200, alignment: 'left',
    sortable: true, filterable: true, searchable: false, resizable: true, reorderable: true, pinnable: true,
    alwaysVisible: false, filterType: 'select', allowedOperators: ['equals'], defaultValue: null,
    metadata: { options: [{ value: 'draft', label: 'Borrador' }] },
  }],
}
function response(id: string): GridDataResponse {
  return { items: [{ Id: id, State: 'draft' }], page: 1, pageSize: 10, totalCount: 1, totalPages: 1, hasNextPage: false, hasPreviousPage: false }
}
function json(value: unknown, status = 200) {
  return new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
}
function scopeFixture(organizationId = north, permissions = ['requests.read']) {
  const controller = new AbortController()
  const epoch = useAuthStore.getState().sessionEpoch
  const scope: OrganizationScope = {
    organizationId, userId: 7, sessionEpoch: epoch, revision: 1, permissions, signal: controller.signal,
    isCurrent: () => !controller.signal.aborted && isCurrentSession(epoch),
    assertCurrent: () => { if (!scope.isCurrent()) throw new DOMException('Scope changed', 'AbortError') },
    invalidateAccess: vi.fn(() => controller.abort()),
  }
  return { scope, controller }
}
function wrapper(scope: OrganizationScope, client = new QueryClient({ defaultOptions: { queries: { retry: false } } })) {
  return ({ children }: { children: ReactNode }) => <OrganizationScopeContext.Provider value={scope}>
    <QueryClientProvider client={client}>{children}</QueryClientProvider>
  </OrganizationScopeContext.Provider>
}
beforeEach(() => {
  useAuthStore.getState().login({ user: { id: 7, email: 'fixture@example.invalid', firstName: 'Fixture', lastName: 'User' },
    accessToken: 'access-fixture', refreshToken: 'refresh-fixture', expiresAt: new Date(Date.now() + 3600000).toISOString() })
})
afterEach(() => { cleanup(); vi.restoreAllMocks(); useAuthStore.getState().logout(); setUiLocale('es-ES') })

describe('organization DataTable adapter', () => {
  it('uses explicit scope paths for data, preferences, views and exports without altering global Weather', async () => {
    const { scope } = scopeFixture()
    const adapter = new DataTableRestAdapter({ organizationScope: scope })
    const fetch = vi.spyOn(globalThis, 'fetch').mockImplementation(async url => {
      if (String(url).endsWith('/download')) return new Response('fixture csv')
      return json({})
    })
    await adapter.listDefinitions()
    await adapter.getDefinition('LabRequests')
    await adapter.getData('LabRequests', request)
    await adapter.getPreferences('LabRequests')
    await adapter.savePreferences('LabRequests', { schemaVersion: 1, expectedRevision: 0, preferences: createDefaultPreferences(definition) })
    await adapter.listViews('LabRequests')
    await adapter.getView('LabRequests', 2)
    await adapter.resetPreferences('LabRequests')
    await adapter.getExportStatus('export-fixture')
    await adapter.downloadExport('export-fixture')
    expect(fetch.mock.calls.slice(0, 10).every(([url, init]) =>
      String(url).includes('/api/organizations/' + north + '/datatable') && init?.signal !== undefined
      && new Headers(init.headers).get('Authorization') === 'Bearer access-fixture')).toBe(true)
    await new DataTableRestAdapter().getDefinition('WeatherForecasts')
    expect(String(fetch.mock.calls[10][0])).toContain('/api/datatable/WeatherForecasts/definition')
  })

  it('aborts stale scoped responses and prevents a late download from completing', async () => {
    const { scope, controller } = scopeFixture()
    const adapter = new DataTableRestAdapter({ organizationScope: scope })
    const old = Promise.withResolvers<Response>()
    const fetch = vi.spyOn(globalThis, 'fetch').mockReturnValue(old.promise)
    const result = adapter.downloadExport('export-fixture')
    await waitFor(() => expect(fetch).toHaveBeenCalled())
    controller.abort()
    old.resolve(new Response('private csv'))
    await expect(result).rejects.toMatchObject({ name: 'AbortError' })
    expect(fetch.mock.calls[0][1]?.signal?.aborted).toBe(true)
  })

  it('invalidates an unavailable permission at the existing technical GridApiError boundary', async () => {
    const { scope } = scopeFixture()
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(json({ code: 'ORGANIZATION_FORBIDDEN' }, 403))
    await expect(new DataTableRestAdapter({ organizationScope: scope }).getData('LabRequests', request))
      .rejects.toMatchObject({ name: 'GridApiError', status: 403, code: 'ORGANIZATION_FORBIDDEN' })
    expect(scope.invalidateAccess).toHaveBeenCalledWith(expect.any(GridApiError))
  })

  it('does not silently accept a global adapter inside an organization scope', () => {
    const { scope } = scopeFixture()
    expect(() => renderHook(() => useGridAdapter({ adapter: new DataTableRestAdapter() }), { wrapper: wrapper(scope) })).toThrow(/does not match the grid scope/)
  })

  it('partitions keys and invalidation by organization/permission/locale without touching Weather', async () => {
    const { scope } = scopeFixture()
    const other = scopeFixture(south).scope
    const client = new QueryClient()
    const raw = gridQueryKeys.views('LabRequests')
    const es = scopeGridKey(scope, raw)
    setUiLocale('en-US')
    const en = scopeGridKey(scope, raw)
    const foreign = scopeGridKey(other, raw)
    const weather = gridQueryKeys.views('WeatherForecasts')
    expect(es).not.toEqual(en)
    expect(en).not.toEqual(foreign)
    for (const key of [es, en, foreign, weather]) client.setQueryData(key, ['fixture'])
    await client.invalidateQueries(scopeGridFilters(scope, raw))
    expect(client.getQueryState(es)?.isInvalidated).toBe(true)
    expect(client.getQueryState(en)?.isInvalidated).toBe(true)
    expect(client.getQueryState(foreign)?.isInvalidated).toBe(false)
    expect(client.getQueryState(weather)?.isInvalidated).toBe(false)
  })

  it('does not display stale scoped page data while a new query is pending', async () => {
    const { scope } = scopeFixture()
    const deferred = Promise.withResolvers<Response>()
    const fetch = vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(json(response(firstId))).mockReturnValueOnce(deferred.promise)
    const { result, rerender } = renderHook(({ page }) => useGridData('LabRequests', { ...request, page }),
      { initialProps: { page: 1 }, wrapper: wrapper(scope) })
    await waitFor(() => expect(result.current.data?.items[0].Id).toBe(firstId))
    rerender({ page: 2 })
    await waitFor(() => expect(fetch).toHaveBeenCalledTimes(2))
    expect(result.current.data).toBeUndefined()
    await act(async () => deferred.resolve(json(response(secondId))))
    await waitFor(() => expect(result.current.data?.items[0].Id).toBe(secondId))
  })

  it('persists scoped preferences only in the user/org/epoch/grant namespace and scoped endpoint', async () => {
    const { scope } = scopeFixture()
    const previousStorage = globalThis.localStorage
    const storage = createMemoryStorage()
    vi.stubGlobal('localStorage', storage)
    try {
      const adapter = new DataTableRestAdapter({ organizationScope: scope })
      const prefs = createDefaultPreferences(definition)
      const fetch = vi.spyOn(globalThis, 'fetch').mockImplementation(async (_url, init) =>
        json({ schemaVersion: 1, revision: init?.method === 'PUT' ? 1 : 0, updatedAt: null, preferences: init?.method === 'PUT' ? prefs : null }))
      const { result } = renderHook(() => useGridPersistenceManager({ tableKey: 'LabRequests', definition, adapter, persistence: { debounceMs: 0 } }),
        { wrapper: wrapper(scope) })
      await waitFor(() => expect(fetch).toHaveBeenCalled())
      await act(async () => { result.current.savePreferences(prefs) })
      await waitFor(() => expect(fetch.mock.calls.some(([, init]) => init?.method === 'PUT')).toBe(true))
      const partition = { sessionEpoch: scope.sessionEpoch, grantFingerprint: await organizationGrantFingerprint(scope.permissions) }
      const keys = createGridPersistenceKeys(7, 'LabRequests', north, partition)
      expect(storage.getItem(keys.preferencesKey)).not.toBeNull()
      expect(storage.getItem(createGridPersistenceKeys(7, 'LabRequests').preferencesKey)).toBeNull()
      expect(fetch.mock.calls.every(([url]) => String(url).includes('/api/organizations/' + north + '/datatable/'))).toBe(true)
    } finally { cleanup(); vi.stubGlobal('localStorage', previousStorage) }
  })
})

describe('scoped BIGINT selected export identity and presentation', () => {
  it('preserves adjacent decimal strings above 2^53 and submits exact string filters', () => {
    const key = resolveSelectedExportKey(definition, 'Id', true)
    expect(key).toBe('Id')
    const identity = resolveSelectedExportIdentity(definition, key)
    expect(identity).toBe('int64String')
    const getId = createRowIdGetter('Id', identity ?? false)
    expect(getId({ Id: firstId }, 0)).toBe(firstId)
    expect(getId({ Id: secondId }, 1)).toBe(secondId)
    expect(getId({ Id: Number(firstId) }, 2)).toBe('__unexportable_row_2')
    const exportRequest = buildSelectedExport({ query: request, rowIds: [firstId, secondId], allMatching: false,
      identityKey: key, identityKind: identity, remote: true, ready: true })
    expect(exportRequest.request?.filters).toEqual([{ id: 'Id', operator: 'in', value: [firstId, secondId] }])
    for (const invalid of [[firstId, firstId], ['09007199254740993'], ['9223372036854775808'], ['0'], ['__unexportable_row_2']]) {
      expect(buildSelectedExport({ query: request, rowIds: invalid, allMatching: false,
        identityKey: key, identityKind: identity, remote: true, ready: true }).request).toBeNull()
    }
  })

  it('localizes known LabRequests metadata without changing state code or IDs', () => {
    const translated = localizeGridDefinition(definition, 'en-US')
    expect(translated?.title).toBe('Laboratory requests')
    expect(translated?.columns[1]).toMatchObject({ title: 'State', metadata: { options: [{ value: 'draft', label: 'Draft' }] } })
    expect(definition.columns[1].metadata).toMatchObject({ options: [{ value: 'draft', label: 'Borrador' }] })
  })
})
