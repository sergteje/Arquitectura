import type { ReactNode } from 'react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, renderHook, waitFor } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import type { DataTableRestAdapter } from '@/components/data-grid/adapters/rest/dataTableRestAdapter'
import {
  useCreateGridView,
  useDeleteGridView,
  useGridData,
  useGridDefinition,
  useGridPreferences,
  useGridView,
  useGridViews,
  useResetGridPreferences,
  useSaveGridPreferences,
  useSetDefaultGridView,
  useUpdateGridView,
} from '@/components/data-grid/hooks'
import { gridQueryKeys } from '@/components/data-grid/adapters/query'
import type {
  GridDataResponse,
  GridDefinition,
  GridPreferences,
  GridQueryRequest,
  GridView,
} from '@/components/data-grid/types'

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
  density: 'compact',
  pageSize: 50,
}

const view: GridView = {
  id: 3,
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

const dataResponse: GridDataResponse = {
  items: [{ Id: 1 }],
  page: 1,
  pageSize: 20,
  totalCount: 1,
  totalPages: 1,
  hasNextPage: false,
  hasPreviousPage: false,
}

function createWrapper() {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: false },
      mutations: { retry: false },
    },
  })

  return {
    queryClient,
    wrapper: ({ children }: { children: ReactNode }) => (
      <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
    ),
  }
}

function createAdapter() {
  return {
    getDefinition: vi.fn().mockResolvedValue(definition),
    getData: vi.fn().mockResolvedValue(dataResponse),
    getPreferences: vi.fn().mockResolvedValue({
      schemaVersion: 1,
      revision: 2,
      updatedAt: null,
      preferences,
    }),
    savePreferences: vi.fn().mockResolvedValue({
      schemaVersion: 1,
      revision: 3,
      updatedAt: null,
      preferences,
    }),
    resetPreferences: vi.fn().mockResolvedValue(undefined),
    listViews: vi.fn().mockResolvedValue([view]),
    getView: vi.fn().mockResolvedValue(view),
    createView: vi.fn().mockResolvedValue(view),
    updateView: vi.fn().mockResolvedValue({ ...view, name: 'Updated' }),
    deleteView: vi.fn().mockResolvedValue(undefined),
    setDefaultView: vi.fn().mockResolvedValue({ ...view, isDefault: true }),
  }
}

describe('grid query hooks', () => {
  it('loads definition and data through the adapter', async () => {
    const adapter = createAdapter()
    const { wrapper } = createWrapper()
    const request: GridQueryRequest = {
      page: 1,
      pageSize: 20,
      search: null,
      sorting: [],
      filters: [],
    }

    const definitionHook = renderHook(
      () => useGridDefinition('WeatherForecasts', { adapter: adapter as unknown as DataTableRestAdapter }),
      { wrapper },
    )
    const dataHook = renderHook(
      () =>
        useGridData('WeatherForecasts', request, {
          adapter: adapter as unknown as DataTableRestAdapter,
        }),
      { wrapper },
    )

    await waitFor(() => expect(definitionHook.result.current.isSuccess).toBe(true))
    await waitFor(() => expect(dataHook.result.current.isSuccess).toBe(true))
    expect(definitionHook.result.current.data).toEqual(definition)
    expect(dataHook.result.current.data).toEqual(dataResponse)
    expect(adapter.getDefinition).toHaveBeenCalledWith('WeatherForecasts', expect.objectContaining({ signal: expect.anything() }))
    expect(adapter.getData).toHaveBeenCalledWith('WeatherForecasts', request, expect.objectContaining({ signal: expect.anything() }))
  })

  it('loads and saves preferences, updating the cached envelope', async () => {
    const adapter = createAdapter()
    const { wrapper, queryClient } = createWrapper()

    const preferencesHook = renderHook(
      () =>
        useGridPreferences('WeatherForecasts', {
          adapter: adapter as unknown as DataTableRestAdapter,
        }),
      { wrapper },
    )
    await waitFor(() => expect(preferencesHook.result.current.isSuccess).toBe(true))
    expect(preferencesHook.result.current.data?.revision).toBe(2)

    const saveHook = renderHook(
      () =>
        useSaveGridPreferences('WeatherForecasts', {
          adapter: adapter as unknown as DataTableRestAdapter,
        }),
      { wrapper },
    )
    await act(async () => {
      await saveHook.result.current.mutateAsync({ expectedRevision: 2, preferences })
    })

    expect(adapter.savePreferences).toHaveBeenCalledWith('WeatherForecasts', {
      schemaVersion: 1,
      expectedRevision: 2,
      preferences,
    })
    expect(queryClient.getQueryData(gridQueryKeys.preferences('WeatherForecasts'))).toMatchObject({
      revision: 3,
    })

    const resetHook = renderHook(
      () =>
        useResetGridPreferences('WeatherForecasts', {
          adapter: adapter as unknown as DataTableRestAdapter,
        }),
      { wrapper },
    )
    await act(async () => {
      await resetHook.result.current.mutateAsync()
    })
    expect(adapter.resetPreferences).toHaveBeenCalledWith('WeatherForecasts')
  })

  it('loads and mutates views', async () => {
    const adapter = createAdapter()
    const { wrapper, queryClient } = createWrapper()
    const adapterOption = { adapter: adapter as unknown as DataTableRestAdapter }

    const viewsHook = renderHook(() => useGridViews('WeatherForecasts', adapterOption), { wrapper })
    const viewHook = renderHook(() => useGridView('WeatherForecasts', 3, adapterOption), { wrapper })
    await waitFor(() => expect(viewsHook.result.current.isSuccess).toBe(true))
    await waitFor(() => expect(viewHook.result.current.isSuccess).toBe(true))
    expect(viewsHook.result.current.data).toEqual([view])

    const createHook = renderHook(() => useCreateGridView('WeatherForecasts', adapterOption), { wrapper })
    await act(async () => {
      await createHook.result.current.mutateAsync({ name: 'Warm' })
    })
    expect(adapter.createView).toHaveBeenCalledWith('WeatherForecasts', { name: 'Warm' })
    expect(queryClient.getQueryData(gridQueryKeys.view('WeatherForecasts', 3))).toEqual(view)

    const updateHook = renderHook(() => useUpdateGridView('WeatherForecasts', adapterOption), { wrapper })
    await act(async () => {
      await updateHook.result.current.mutateAsync({ id: 3, request: { name: 'Updated' } })
    })
    expect(adapter.updateView).toHaveBeenCalledWith('WeatherForecasts', 3, { name: 'Updated' })

    const defaultHook = renderHook(() => useSetDefaultGridView('WeatherForecasts', adapterOption), { wrapper })
    await act(async () => {
      await defaultHook.result.current.mutateAsync(3)
    })
    expect(adapter.setDefaultView).toHaveBeenCalledWith('WeatherForecasts', 3)

    const deleteHook = renderHook(() => useDeleteGridView('WeatherForecasts', adapterOption), { wrapper })
    await act(async () => {
      await deleteHook.result.current.mutateAsync(3)
    })
    expect(adapter.deleteView).toHaveBeenCalledWith('WeatherForecasts', 3)
  })
})
