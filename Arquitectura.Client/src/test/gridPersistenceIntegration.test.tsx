import type { ReactNode } from 'react'
import 'fake-indexeddb/auto'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import {
  DataGrid,
  DataGridDensityMenu,
  useDataGridContext,
} from '@/components/data-grid'
import {
  createPreferencesCacheRecord,
  createDefaultPreferences,
  createIndexedDbProvider,
  createLocalStorageProvider,
} from '@/components/data-grid/persistence'
import type {
  GridDefinitionCacheRecord,
  GridPreferencesCacheRecord,
  GridRemotePreferencesProvider,
} from '@/components/data-grid/persistence'
import type { GridDataResponse, GridDefinition, GridPreferences } from '@/components/data-grid/types'
import type { DataTableRestAdapter } from '@/components/data-grid/adapters/rest/dataTableRestAdapter'
import { createMemoryProvider, createMemoryStorage } from './persistenceTestUtils'

const definitionV1: GridDefinition = {
  tableKey: 'WeatherForecasts',
  title: 'Cached forecasts',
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
  columns: [
    {
      key: 'Old',
      title: 'Old',
      description: null,
      dataType: 'string',
      renderer: 'text',
      format: null,
      defaultVisible: true,
      order: 1,
      width: 120,
      minWidth: 80,
      maxWidth: 160,
      alignment: null,
      sortable: true,
      filterable: true,
      searchable: false,
      resizable: true,
      reorderable: true,
      pinnable: true,
      alwaysVisible: false,
      filterType: null,
      allowedOperators: ['equals'],
      defaultValue: null,
      metadata: null,
    },
    {
      key: 'Summary',
      title: 'Summary',
      description: null,
      dataType: 'string',
      renderer: 'text',
      format: null,
      defaultVisible: true,
      order: 2,
      width: 160,
      minWidth: 100,
      maxWidth: 300,
      alignment: null,
      sortable: true,
      filterable: true,
      searchable: true,
      resizable: true,
      reorderable: true,
      pinnable: true,
      alwaysVisible: false,
      filterType: null,
      allowedOperators: ['contains'],
      defaultValue: null,
      metadata: null,
    },
  ],
}

const definitionV2: GridDefinition = {
  ...definitionV1,
  title: 'Remote forecasts',
  definitionVersion: 2,
  columns: [
    {
      ...definitionV1.columns[1],
      key: 'Id',
      title: 'ID',
      dataType: 'integer',
      order: 1,
      width: 80,
      minWidth: 60,
      maxWidth: 120,
    },
    {
      ...definitionV1.columns[1],
      key: 'Summary',
      order: 2,
    },
  ],
}

const data: GridDataResponse = {
  items: [{ Id: 1, Summary: 'Warm' }],
  page: 1,
  pageSize: 20,
  totalCount: 1,
  totalPages: 1,
  hasNextPage: false,
  hasPreviousPage: false,
}

function createWrapper() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  })
  return ({ children }: { children: ReactNode }) => (
    <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
  )
}

function Probe() {
  const grid = useDataGridContext()
  return (
    <div>
      <span data-testid="title">{grid.definition?.title ?? 'none'}</span>
      <span data-testid="version">{grid.definition?.definitionVersion ?? 0}</span>
      <span data-testid="page-size">{grid.query.pageSize}</span>
      <span data-testid="density">{grid.visual.density}</span>
      <span data-testid="order">{grid.visual.columnOrder.join(',')}</span>
      <span data-testid="summary-visible">
        {String(grid.visual.columnVisibility.Summary ?? 'missing')}
      </span>
      <span data-testid="widths">{JSON.stringify(grid.visual.columnSizing)}</span>
      <span data-testid="sync">{grid.sync.status}</span>
      <DataGridDensityMenu />
    </div>
  )
}

function cachedPreferences(overrides: Partial<GridPreferences> = {}): GridPreferences {
  return {
    columns: [
      { key: 'Old', visible: true, order: 0, width: 120, pinned: null },
      { key: 'Summary', visible: false, order: 1, width: 999, pinned: 'right' },
    ],
    sorting: [
      { id: 'Old', desc: true },
      { id: 'Summary', desc: true },
    ],
    density: 'compact',
    pageSize: 500,
    ...overrides,
  }
}

describe('grid persistence integration', () => {
  it('applies cached definition and preferences before remote requests resolve', async () => {
    const definitionProvider = createMemoryProvider<GridDefinitionCacheRecord>({
      definition: definitionV1,
      cachedAt: '2026-12-20T00:00:00Z',
    })
    const preferencesProvider = createMemoryProvider<GridPreferencesCacheRecord>(
      createPreferencesCacheRecord(cachedPreferences({ pageSize: 50 }), 1, { pending: false }),
    )
    const pending = new Promise<never>(() => undefined)
    const remote: GridRemotePreferencesProvider = {
      load: vi.fn(() => pending),
      save: vi.fn(),
      reset: vi.fn(),
    }
    const adapter = {
      getDefinition: vi.fn(() => pending),
      getData: vi.fn(),
      getPreferences: vi.fn(),
    } as unknown as DataTableRestAdapter

    render(
      <DataGrid
        tableKey="WeatherForecasts"
        data={data}
        adapter={adapter}
        persistence={{
          userId: 7,
          definitionProvider,
          preferencesProvider,
          remoteProvider: remote,
        }}
      >
        <Probe />
      </DataGrid>,
      { wrapper: createWrapper() },
    )

    await waitFor(() => expect(screen.getByTestId('title')).toHaveTextContent('Cached forecasts'))
    expect(screen.getByTestId('version')).toHaveTextContent('1')
    expect(screen.getByTestId('page-size')).toHaveTextContent('50')
    expect(screen.getByTestId('density')).toHaveTextContent('compact')
    expect(screen.getByTestId('summary-visible')).toHaveTextContent('false')
    expect(adapter.getPreferences).not.toHaveBeenCalled()
  })

  it('reconciles preferences when the remote definition version changes and syncs local edits', async () => {
    const definitionProvider = createMemoryProvider<GridDefinitionCacheRecord>({
      definition: definitionV1,
      cachedAt: '2026-12-20T00:00:00Z',
    })
    const preferencesProvider = createMemoryProvider<GridPreferencesCacheRecord>(
      createPreferencesCacheRecord(cachedPreferences(), 1, { pending: false }),
    )
    const savePreferences = vi.fn(async (
      _tableKey: string,
      request: { preferences: GridPreferences; expectedRevision: number },
    ) => ({
      schemaVersion: 1,
      revision: request.expectedRevision + 1,
      updatedAt: '2026-12-21T12:00:00Z',
      preferences: request.preferences,
    }))
    const adapter = {
      getDefinition: vi.fn().mockResolvedValue(definitionV2),
      getPreferences: vi.fn().mockResolvedValue({
        schemaVersion: 1,
        revision: 2,
        updatedAt: null,
        preferences: cachedPreferences(),
      }),
      savePreferences,
      getData: vi.fn(),
    } as unknown as DataTableRestAdapter

    render(
      <DataGrid
        tableKey="WeatherForecasts"
        data={data}
        adapter={adapter}
        persistence={{
          userId: 7,
          debounceMs: 0,
          retryDelayMs: 0,
          definitionProvider,
          preferencesProvider,
        }}
      >
        <Probe />
      </DataGrid>,
      { wrapper: createWrapper() },
    )

    await waitFor(() => expect(screen.getByTestId('title')).toHaveTextContent('Remote forecasts'))
    await waitFor(() => expect(screen.getByTestId('version')).toHaveTextContent('2'))
    expect(screen.getByTestId('order')).toHaveTextContent('Summary,Id')
    expect(screen.getByTestId('density')).toHaveTextContent('compact')
    expect(screen.getByTestId('page-size')).toHaveTextContent('100')
    expect(screen.getByTestId('widths')).toHaveTextContent('"Summary":300')
    expect(screen.getByTestId('density')).toHaveTextContent('compact')
    expect(screen.getByTestId('widths')).toHaveTextContent('"Id":80')
    await waitFor(() =>
      expect(definitionProvider.value?.definition.definitionVersion).toBe(2),
    )

    const user = userEvent.setup()
    await user.selectOptions(screen.getByLabelText('Densidad'), 'spacious')
    await waitFor(() => expect(savePreferences).toHaveBeenCalled())
    const [, request] = savePreferences.mock.calls[0]
    expect(request.expectedRevision).toBe(2)
    expect(request.preferences.density).toBe('spacious')
    await waitFor(() =>
      expect(preferencesProvider.value).toMatchObject({
        revision: 3,
        pending: false,
      }),
    )
    expect(preferencesProvider.value?.preferences.density).toBe('spacious')
  })

  it.each([
    ['remote', 'localStorage'],
    ['pending', 'localStorage'],
    ['empty', 'localStorage'],
    ['remote', 'IndexedDB'],
    ['pending', 'IndexedDB'],
    ['empty', 'IndexedDB'],
  ] as const)(
    'does not apply an obsolete %s preferences event after a newer local edit in %s',
    async (source, storage) => {
      const initial = source === 'pending'
        ? createPreferencesCacheRecord({ ...createDefaultPreferences(definitionV2), density: 'compact' }, 1, { pending: true })
        : null
      const key = `grid-fe05-race-${source}-${storage}`
      const storageFixture = createMemoryStorage()
      const openProvider = () => storage === 'localStorage'
        ? createLocalStorageProvider<GridPreferencesCacheRecord>(key, storageFixture)
        : createIndexedDbProvider<GridPreferencesCacheRecord>(key, { dbName: key })
      const preferencesProvider = openProvider()
      await preferencesProvider.remove()
      if (initial) await preferencesProvider.save(initial)
      const release = Promise.withResolvers<void>()
      let writeStarted = false
      const deferWrite = async () => {
        writeStarted = true
        await release.promise
      }
      if (source === 'empty') {
        const remove = preferencesProvider.remove.bind(preferencesProvider)
        vi.spyOn(preferencesProvider, 'remove').mockImplementationOnce(async () => {
          await deferWrite()
          await remove()
        })
      } else {
        const save = preferencesProvider.save.bind(preferencesProvider)
        vi.spyOn(preferencesProvider, 'save').mockImplementationOnce(async (record) => {
          await deferWrite()
          await save(record)
        })
      }
      const remote: GridRemotePreferencesProvider = {
        load: vi.fn().mockResolvedValue({
          schemaVersion: 1,
          revision: 2,
          updatedAt: null,
          preferences: source === 'empty' ? null : { ...createDefaultPreferences(definitionV2), density: 'compact' },
        }),
        save: vi.fn(),
        reset: vi.fn(),
      }
      const adapter = { getDefinition: vi.fn(), getData: vi.fn() } as unknown as DataTableRestAdapter

      render(
        <DataGrid
          tableKey="WeatherForecasts"
          definition={definitionV2}
          data={data}
          adapter={adapter}
          persistence={{
            userId: 7,
            debounceMs: 60_000,
            definitionProvider: createMemoryProvider<GridDefinitionCacheRecord>(),
            preferencesProvider,
            remoteProvider: remote,
            createBroadcastChannel: () => null,
          }}
        >
          <Probe />
        </DataGrid>,
        { wrapper: createWrapper() },
      )

      await waitFor(() => expect(writeStarted).toBe(true))
      await userEvent.setup().selectOptions(screen.getByLabelText('Densidad'), 'spacious')
      expect(screen.getByTestId('density')).toHaveTextContent('spacious')
      await act(async () => { release.resolve() })
      // Read through a separate provider instance, not the manager's in-memory record.
      const reopened = openProvider()
      await waitFor(async () => expect(await reopened.load()).toMatchObject({
        revision: 2,
        pending: true,
        preferences: { density: 'spacious' },
      }))
      if (storage === 'localStorage') {
        expect(JSON.parse(storageFixture.getItem(key)!)).toMatchObject({
          revision: 2,
          pending: true,
          preferences: { density: 'spacious' },
        })
      }
      // The completed obsolete cache write must not overwrite the visible newer edit.
      expect(screen.getByTestId('density')).toHaveTextContent('spacious')
      expect(screen.getByTestId('sync')).toHaveTextContent('pending')
      expect(remote.save).not.toHaveBeenCalled()
      await reopened.remove()
    },
  )

  it('keeps local preferences and reports sync error when remote save fails', async () => {
    const definitionProvider = createMemoryProvider<GridDefinitionCacheRecord>({
      definition: definitionV2,
      cachedAt: '2026-12-20T00:00:00Z',
    })
    const preferencesProvider = createMemoryProvider<GridPreferencesCacheRecord>(
      createPreferencesCacheRecord(createDefaultPreferences(definitionV2), 2, {
        pending: false,
      }),
    )
    const remote: GridRemotePreferencesProvider = {
      load: vi.fn().mockResolvedValue({
        schemaVersion: 1,
        revision: 2,
        updatedAt: null,
        preferences: createDefaultPreferences(definitionV2),
      }),
      save: vi.fn().mockRejectedValue(new Error('server unavailable')),
      reset: vi.fn(),
    }
    const adapter = {
      getDefinition: vi.fn().mockResolvedValue(definitionV2),
      getData: vi.fn(),
    } as unknown as DataTableRestAdapter

    render(
      <DataGrid
        tableKey="WeatherForecasts"
        data={data}
        adapter={adapter}
        persistence={{
          userId: 7,
          debounceMs: 0,
          retryDelayMs: 0,
          maxRetries: 2,
          definitionProvider,
          preferencesProvider,
          remoteProvider: remote,
        }}
      >
        <Probe />
      </DataGrid>,
      { wrapper: createWrapper() },
    )

    await waitFor(() => expect(screen.getByTestId('density')).toHaveTextContent('comfortable'))
    await userEvent.setup().selectOptions(screen.getByLabelText('Densidad'), 'compact')

    await waitFor(() => expect(screen.getByTestId('sync')).toHaveTextContent('error'))
    expect(screen.getByTestId('density')).toHaveTextContent('compact')
    expect(preferencesProvider.value).toMatchObject({
      pending: true,
      preferences: { density: 'compact' },
    })
  })
})
