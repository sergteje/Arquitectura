import { parseOrganizationId } from '@/services/organizationsApi'
import 'fake-indexeddb/auto'
import { describe, expect, it, vi } from 'vitest'
import {
  GridDefinitionCache,
  GridPreferencesCache,
  GridRemotePersistenceProvider,
  arePreferencesEqual,
  createDefaultPreferences,
  createGridPersistenceKeys,
  createIndexedDbProvider,
  createLocalStorageProvider,
  createPreferencesCacheRecord,
  isPreferencesConflictError,
  preferencesFromState,
  reconcilePreferences,
} from '@/components/data-grid/persistence'
import { GridApiError } from '@/components/data-grid/adapters/rest/dataTableRestAdapter'
import type { GridDefinition, GridPreferences } from '@/components/data-grid/types'
import type { GridQueryState, GridVisualState } from '@/components/data-grid/core/state'
import { createMemoryStorage } from './persistenceTestUtils'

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
  columns: [
    {
      key: 'Id',
      title: 'ID',
      description: null,
      dataType: 'integer',
      renderer: 'number',
      format: null,
      defaultVisible: true,
      order: 1,
      width: 80,
      minWidth: 60,
      maxWidth: 120,
      alignment: 'right',
      sortable: true,
      filterable: true,
      searchable: false,
      resizable: true,
      reorderable: true,
      pinnable: true,
      alwaysVisible: true,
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

describe('grid persistence keys and providers', () => {
  it('builds user and table scoped keys', () => {
    expect(createGridPersistenceKeys(7, 'WeatherForecasts')).toEqual({
      definitionKey: 'datagrid:v1:7:WeatherForecasts:definition',
      preferencesKey: 'datagrid:v1:7:WeatherForecasts:preferences',
    })
  })

  it('separates organization storage from global, other organizations, users and table delimiters', () => {
    const north = parseOrganizationId('9007199254740993')!
    const south = parseOrganizationId('9007199254740994')!
    const partition = { sessionEpoch: 1, grantFingerprint: 'a'.repeat(64) }
    const keys = [
      createGridPersistenceKeys(7, 'Forecasts:private', north, partition).preferencesKey,
      createGridPersistenceKeys(7, 'Forecasts:private', south, partition).preferencesKey,
      createGridPersistenceKeys(8, 'Forecasts:private', north, partition).preferencesKey,
      createGridPersistenceKeys(7, 'Forecasts:private').preferencesKey,
      createGridPersistenceKeys(7, 'Forecasts%3Aprivate', north, partition).preferencesKey,
      createGridPersistenceKeys(7, 'Forecasts:private', north, { ...partition, sessionEpoch: 2 }).preferencesKey,
      createGridPersistenceKeys(7, 'Forecasts:private', north, { ...partition, grantFingerprint: 'b'.repeat(64) }).preferencesKey,
    ]
    expect(new Set(keys).size).toBe(keys.length)
    expect(keys[0]).toContain(north)
  })

  it('stores values in localStorage and tolerates invalid JSON', async () => {
    const storage = createMemoryStorage()
    const provider = createLocalStorageProvider<{ value: number }>('test:key', storage)

    await provider.save({ value: 3 })
    expect(storage.getItem('test:key')).toBe('{"value":3}')
    await expect(provider.load()).resolves.toEqual({ value: 3 })

    storage.setItem('test:key', '{bad json')
    await expect(provider.load()).resolves.toBeNull()

    await provider.remove()
    expect(storage.getItem('test:key')).toBeNull()
  })

  it('stores values in IndexedDB and removes them', async () => {
    const provider = createIndexedDbProvider<{ name: string }>('idb-key', {
      dbName: `test-db-${Date.now()}`,
      storeName: 'cache',
    })

    await expect(provider.load()).resolves.toBeNull()
    await provider.save({ name: 'Warm' })
    await expect(provider.load()).resolves.toEqual({ name: 'Warm' })
    await provider.remove()
    await expect(provider.load()).resolves.toBeNull()
  })

  it('loads and validates definition and preference caches', async () => {
    const storage = createMemoryStorage()
    const definitionCache = new GridDefinitionCache(
      createLocalStorageProvider('definition', storage),
    )
    const preferencesCache = new GridPreferencesCache(
      createLocalStorageProvider('preferences', storage),
    )

    await definitionCache.save(definition)
    const loadedDefinition = await definitionCache.load()
    expect(loadedDefinition?.definition.tableKey).toBe('WeatherForecasts')

    const record = createPreferencesCacheRecord(createDefaultPreferences(definition), 2)
    await preferencesCache.save(record)
    expect((await preferencesCache.load())?.revision).toBe(2)

    storage.setItem('definition', JSON.stringify({ definition: { tableKey: 5 } }))
    await expect(definitionCache.load()).resolves.toBeNull()
    storage.setItem('preferences', JSON.stringify({ revision: 'bad' }))
    await expect(preferencesCache.load()).resolves.toBeNull()
  })
})

describe('preference reconciliation', () => {
  it('creates defaults from the definition', () => {
    const defaults = createDefaultPreferences(definition)
    expect(defaults.columns).toEqual([
      { key: 'Id', visible: true, order: 0, width: 80, pinned: null },
      { key: 'Summary', visible: true, order: 1, width: 160, pinned: null },
    ])
    expect(defaults.density).toBe('comfortable')
    expect(defaults.pageSize).toBe(20)
  })

  it('reconciles columns, widths, sorting, density and page size across definition versions', () => {
    const oldPreferences: GridPreferences = {
      columns: [
        { key: 'Removed', visible: true, order: 0, width: 100, pinned: 'left' },
        { key: 'Summary', visible: false, order: 2, width: 999, pinned: 'right' },
        { key: 'Summary', visible: true, order: 3, width: 50, pinned: null },
      ],
      sorting: [
        { id: 'Removed', desc: true },
        { id: 'Summary', desc: true },
        { id: 'Summary', desc: false },
      ],
      density: 'spacious',
      pageSize: 500,
    }

    const nextDefinition: GridDefinition = {
      ...definition,
      definitionVersion: 2,
      defaultDensity: 'comfortable',
      columns: [
        ...definition.columns,
        {
          ...definition.columns[1],
          key: 'Date',
          title: 'Date',
          dataType: 'date',
          order: 3,
          width: 140,
          minWidth: 100,
          maxWidth: 200,
          defaultVisible: false,
        },
      ],
    }

    const reconciled = reconcilePreferences(oldPreferences, nextDefinition)
    expect(reconciled.columns).toEqual([
      { key: 'Summary', visible: false, order: 0, width: 300, pinned: 'right' },
      { key: 'Id', visible: true, order: 1, width: 80, pinned: null },
      { key: 'Date', visible: false, order: 2, width: 140, pinned: null },
    ])
    expect(reconciled.sorting).toEqual([{ id: 'Summary', desc: true }])
    expect(reconciled.density).toBe('spacious')
    expect(reconciled.pageSize).toBe(100)
  })

  it('builds preferences from visual/query state and compares them', () => {
    const visual: GridVisualState = {
      columnVisibility: { Id: true, Summary: false },
      columnOrder: ['Summary', 'Id'],
      columnSizing: { Summary: 220, Id: 90 },
      columnPinning: { left: [], right: ['Summary'] },
      density: 'compact',
    }
    const query: Pick<GridQueryState, 'sorting' | 'pageSize'> = {
      sorting: [{ id: 'Summary', desc: true }],
      pageSize: 50,
    }

    const preferences = preferencesFromState(visual, query, definition)
    expect(preferences).toEqual({
      columns: [
        { key: 'Summary', visible: false, order: 0, width: 220, pinned: 'right' },
        { key: 'Id', visible: true, order: 1, width: 90, pinned: null },
      ],
      sorting: [{ id: 'Summary', desc: true }],
      density: 'compact',
      pageSize: 50,
    })
    expect(arePreferencesEqual(preferences, { ...preferences })).toBe(true)
    expect(arePreferencesEqual(preferences, { ...preferences, density: 'comfortable' })).toBe(false)
    expect(arePreferencesEqual(null, preferences)).toBe(false)
  })
})

describe('remote persistence provider', () => {
  it('delegates preferences and views to the REST adapter', async () => {
    const adapter = {
      getPreferences: vi.fn().mockResolvedValue({
        schemaVersion: 1,
        revision: 1,
        updatedAt: null,
        preferences: null,
      }),
      savePreferences: vi.fn().mockResolvedValue({
        schemaVersion: 1,
        revision: 2,
        updatedAt: null,
        preferences: null,
      }),
      resetPreferences: vi.fn().mockResolvedValue(undefined),
      listViews: vi.fn().mockResolvedValue([]),
      getView: vi.fn().mockResolvedValue({ id: 1 }),
      createView: vi.fn().mockResolvedValue({ id: 1 }),
      updateView: vi.fn().mockResolvedValue({ id: 1 }),
      deleteView: vi.fn().mockResolvedValue(undefined),
      setDefaultView: vi.fn().mockResolvedValue({ id: 1 }),
    }
    const provider = new GridRemotePersistenceProvider(
      adapter as unknown as ConstructorParameters<typeof GridRemotePersistenceProvider>[0],
      'WeatherForecasts',
    )
    const preferences = createDefaultPreferences(definition)

    await provider.load()
    await provider.save(preferences, 1)
    await provider.reset()
    await provider.listViews()
    await provider.getView(1)
    await provider.createView({ name: 'Warm' })
    await provider.updateView(1, { name: 'Warm 2' })
    await provider.deleteView(1)
    await provider.setDefaultView(1)

    expect(adapter.getPreferences).toHaveBeenCalledWith('WeatherForecasts')
    expect(adapter.savePreferences).toHaveBeenCalledWith('WeatherForecasts', {
      schemaVersion: 1,
      expectedRevision: 1,
      preferences,
    })
    expect(adapter.resetPreferences).toHaveBeenCalledWith('WeatherForecasts')
    expect(adapter.createView).toHaveBeenCalledWith('WeatherForecasts', { name: 'Warm' })
    expect(adapter.updateView).toHaveBeenCalledWith('WeatherForecasts', 1, { name: 'Warm 2' })
    expect(adapter.deleteView).toHaveBeenCalledWith('WeatherForecasts', 1)
    expect(adapter.setDefaultView).toHaveBeenCalledWith('WeatherForecasts', 1)
  })

  it('detects conflict errors from status or code', () => {
    expect(isPreferencesConflictError(new GridApiError('conflict', { status: 409 }))).toBe(true)
    expect(
      isPreferencesConflictError(new GridApiError('conflict', { code: 'PREFERENCES_CONFLICT' })),
    ).toBe(true)
    expect(isPreferencesConflictError(new Error('offline'))).toBe(false)
  })
})
