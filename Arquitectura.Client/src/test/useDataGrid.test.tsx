import type { ReactNode } from 'react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, render, renderHook, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import {
  DataGrid,
  useDataGrid,
  useDataGridContext,
} from '@/components/data-grid/core'
import type { DataTableRestAdapter } from '@/components/data-grid/adapters/rest/dataTableRestAdapter'
import type {
  GridDataResponse,
  GridDefinition,
  GridView,
} from '@/components/data-grid/types'

const definition: GridDefinition = {
  tableKey: 'WeatherForecasts',
  title: 'Forecasts',
  description: null,
  definitionVersion: 2,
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
      key: 'Summary',
      title: 'Summary',
      description: null,
      dataType: 'string',
      renderer: 'text',
      format: null,
      defaultVisible: false,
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
      resizable: false,
      reorderable: true,
      pinnable: false,
      alwaysVisible: true,
      filterType: null,
      allowedOperators: ['equals'],
      defaultValue: null,
      metadata: null,
    },
  ],
}

const data: GridDataResponse = {
  items: [
    { Id: 1, Summary: 'Warm' },
    { Id: 2, Summary: 'Cold' },
  ],
  page: 1,
  pageSize: 20,
  totalCount: 2,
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

  return ({ children }: { children: ReactNode }) => (
    <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
  )
}

describe('useDataGrid', () => {
  afterEach(() => {
    vi.useRealTimers()
  })

  it('initializes state from the definition and resets page on query changes', () => {
    const wrapper = createWrapper()
    const { result } = renderHook(
      () => useDataGrid({ definition, data, searchDebounceMs: 0 }),
      { wrapper },
    )

    expect(result.current.definition).toEqual(definition)
    expect(result.current.query).toMatchObject({
      page: 1,
      pageSize: 20,
      search: '',
      sorting: [],
      filters: [],
    })
    expect(result.current.visual.columnOrder).toEqual(['Id', 'Summary'])
    expect(result.current.visual.columnVisibility).toEqual({ Id: true, Summary: false })
    expect(result.current.columns.map((column) => column.key)).toEqual(['Id', 'Summary'])

    act(() => result.current.setPage(3))
    expect(result.current.query.page).toBe(3)
    act(() => result.current.setSearch('sun'))
    expect(result.current.query.page).toBe(1)
    expect(result.current.query.search).toBe('sun')

    act(() => result.current.setPage(2))
    act(() => result.current.setFilters([{ id: 'Summary', operator: 'contains', value: 's' }]))
    expect(result.current.query.page).toBe(1)
    expect(result.current.query.filters).toHaveLength(1)

    act(() => result.current.setPage(2))
    act(() => result.current.toggleSort('Summary'))
    expect(result.current.query.page).toBe(1)
    expect(result.current.query.sorting).toEqual([{ id: 'Summary', desc: false }])

    act(() => result.current.setPage(2))
    act(() => result.current.setPageSize(250))
    expect(result.current.query.page).toBe(1)
    expect(result.current.query.pageSize).toBe(100)

    act(() => result.current.addFilter({ id: 'Id', operator: 'equals', value: 1 }))
    expect(result.current.query.filters).toHaveLength(2)
    act(() => result.current.updateFilter({ id: 'Id', operator: 'equals', value: 2 }))
    expect(result.current.query.filters[1].value).toBe(2)
    act(() => result.current.removeFilter('Summary'))
    expect(result.current.query.filters).toEqual([{ id: 'Id', operator: 'equals', value: 2 }])
    act(() => result.current.clearFilters())
    expect(result.current.query.filters).toEqual([])
  })

  it('groups rows by a column, resets sorting and keeps sorting on the group column only', () => {
    const wrapper = createWrapper()
    const { result } = renderHook(() => useDataGrid({ definition, data }), { wrapper })

    act(() => result.current.setSorting([{ id: 'Summary', desc: true }]))
    act(() => result.current.setPage(3))
    act(() => result.current.setGroupBy(['Summary']))
    expect(result.current.query).toMatchObject({ page: 1, groupBy: ['Summary'], sorting: [] })
    expect(result.current.queryRequest.groupBy).toEqual(['Summary'])

    act(() => result.current.toggleSort('Id'))
    expect(result.current.query.sorting).toEqual([])
    act(() => result.current.setSorting([{ id: 'Summary', desc: true }]))
    expect(result.current.query.sorting).toEqual([{ id: 'Summary', desc: true }])

    act(() => result.current.setGroupBy(['Summary', 'Id']))
    expect(result.current.query.groupBy).toEqual(['Summary', 'Id'])
    expect(result.current.queryRequest.groupBy).toEqual(['Summary', 'Id'])
    act(() => result.current.toggleSort('Id'))
    expect(result.current.query.sorting).toEqual([{ id: 'Id', desc: false }])

    act(() => result.current.setGroupBy(['Missing']))
    expect(result.current.query.groupBy).toEqual(['Summary', 'Id'])
    act(() => result.current.setGroupBy([]))
    expect(result.current.query.groupBy).toEqual([])
    expect(result.current.queryRequest.groupBy).toBeNull()
  })

  it('debounces the search sent to the data request', () => {
    vi.useFakeTimers()
    const wrapper = createWrapper()
    const { result } = renderHook(
      () => useDataGrid({ definition, data, searchDebounceMs: 200 }),
      { wrapper },
    )

    expect(result.current.queryRequest.search).toBeNull()
    act(() => result.current.setSearch('abc'))
    expect(result.current.query.search).toBe('abc')
    expect(result.current.queryRequest.search).toBeNull()

    act(() => vi.advanceTimersByTime(200))
    expect(result.current.queryRequest.search).toBe('abc')
  })

  it('updates visual state respecting column constraints', () => {
    const wrapper = createWrapper()
    const { result } = renderHook(() => useDataGrid({ definition, data }), { wrapper })

    act(() => result.current.toggleColumnVisibility('Summary'))
    expect(result.current.visual.columnVisibility.Summary).toBe(true)
    act(() => result.current.toggleColumnVisibility('Id'))
    expect(result.current.visual.columnVisibility.Id).toBe(true)
    act(() => result.current.setColumnVisibility('Summary', false))
    expect(result.current.visual.columnVisibility.Summary).toBe(false)
    act(() => result.current.setColumnVisibility('Unknown', true))
    expect(result.current.visual.columnVisibility.Unknown).toBeUndefined()

    act(() => result.current.setColumnWidth('Summary', 10))
    expect(result.current.visual.columnSizing.Summary).toBe(100)
    act(() => result.current.setColumnWidth('Summary', 999))
    expect(result.current.visual.columnSizing.Summary).toBe(300)
    act(() => result.current.setColumnWidth('Id', 100))
    expect(result.current.visual.columnSizing.Id).toBe(80)

    act(() => result.current.setColumnPinned('Summary', 'left'))
    expect(result.current.visual.columnPinning).toEqual({ left: ['Summary'], right: [] })
    act(() => result.current.setColumnPinned('Id', 'left'))
    expect(result.current.visual.columnPinning.left).toEqual(['Summary'])
    act(() => result.current.setColumnPinned('Summary', null))
    expect(result.current.visual.columnPinning).toEqual({ left: [], right: [] })

    act(() => result.current.setColumnOrder(['Summary', 'Unknown']))
    expect(result.current.visual.columnOrder).toEqual(['Summary', 'Id'])
    act(() => result.current.moveColumn('Summary', 1))
    expect(result.current.visual.columnOrder).toEqual(['Id', 'Summary'])
    act(() => result.current.setDensity('compact'))
    expect(result.current.visual.density).toBe('compact')
  })

  it('selects page rows and applies views over current state', () => {
    const wrapper = createWrapper()
    const { result } = renderHook(() => useDataGrid({ definition, data }), { wrapper })

    act(() => result.current.selectPageRows(true))
    expect(result.current.selectedRowIds).toEqual(['1', '2'])
    expect(result.current.selectedRowCount).toBe(2)
    act(() => result.current.toggleRowSelection('1'))
    expect(result.current.selectedRowIds).toEqual(['2'])
    act(() => result.current.setRowSelected('3', true))
    expect(result.current.selectedRowIds).toEqual(['2', '3'])
    act(() => result.current.clearSelection())
    expect(result.current.selectedRowIds).toEqual([])

    act(() => result.current.setPage(4))
    const view: GridView = {
      id: 9,
      tableKey: 'WeatherForecasts',
      name: 'Warm',
      description: null,
      configuration: {
        schemaVersion: 1,
        filters: [{ id: 'Summary', operator: 'contains', value: 'Warm' }],
        search: 'wa',
        sorting: [{ id: 'Summary', desc: true }],
        groupBy: ['Summary'],
        pageSize: 50,
        density: 'spacious',
        columns: [
          { key: 'Id', visible: true, order: 2, width: 90, pinned: 'right' },
          { key: 'Summary', visible: true, order: 1, width: 180, pinned: 'left' },
        ],
      },
      isDefault: false,
      isShared: false,
      isOwner: true,
      createdAt: null,
      updatedAt: null,
    }

    act(() => result.current.applyView(view))
    expect(result.current.view).toEqual({ activeViewId: 9, activeViewName: 'Warm' })
    expect(result.current.query).toMatchObject({
      page: 1,
      pageSize: 50,
      search: 'wa',
      sorting: [{ id: 'Summary', desc: true }],
      groupBy: ['Summary'],
    })
    expect(result.current.query.filters).toEqual([
      { id: 'Summary', operator: 'contains', value: 'Warm' },
    ])
    expect(result.current.visual.density).toBe('spacious')
    expect(result.current.visual.columnOrder).toEqual(['Summary', 'Id'])
    expect(result.current.visual.columnVisibility).toEqual({ Id: true, Summary: true })
    expect(result.current.visual.columnSizing).toEqual({ Id: 90, Summary: 180 })
    expect(result.current.visual.columnPinning).toEqual({ left: ['Summary'], right: [] })
  })

  it('provides context through DataGrid and DataGridProvider', () => {
    const wrapper = createWrapper()

    function Probe() {
      const grid = useDataGridContext()
      return (
        <div>
          <span data-testid="table-key">{grid.definition?.tableKey}</span>
          <span data-testid="page">{grid.query.page}</span>
          <button type="button" onClick={() => grid.setPage(2)}>
            next
          </button>
        </div>
      )
    }

    render(
      <DataGrid definition={definition} data={data}>
        <Probe />
      </DataGrid>,
      { wrapper },
    )

    expect(screen.getByTestId('table-key')).toHaveTextContent('WeatherForecasts')
    expect(screen.getByTestId('page')).toHaveTextContent('1')
    act(() => screen.getByText('next').click())
    expect(screen.getByTestId('page')).toHaveTextContent('2')
  })

  it('loads definition, preferences and data in declarative mode', async () => {
    const adapter = {
      getDefinition: vi.fn().mockResolvedValue(definition),
      getPreferences: vi.fn().mockResolvedValue({
        schemaVersion: 1,
        revision: 2,
        updatedAt: null,
        preferences: {
          columns: [
            { key: 'Summary', visible: true, order: 2, width: 170, pinned: 'left' },
            { key: 'Id', visible: true, order: 1, width: 80, pinned: null },
          ],
          sorting: [{ id: 'Summary', desc: true }],
          density: 'compact',
          pageSize: 50,
        },
      }),
      getData: vi.fn().mockResolvedValue(data),
    } as unknown as DataTableRestAdapter

    function Probe() {
      const grid = useDataGridContext()
      return (
        <div>
          <span data-testid="title">{grid.definition?.title}</span>
          <span data-testid="page-size">{grid.query.pageSize}</span>
          <span data-testid="density">{grid.visual.density}</span>
          <span data-testid="summary-visible">{String(grid.visual.columnVisibility.Summary)}</span>
          <span data-testid="items">{grid.data?.items.length ?? 0}</span>
        </div>
      )
    }

    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <DataGrid tableKey="WeatherForecasts" adapter={adapter}>
          <Probe />
        </DataGrid>
      </QueryClientProvider>,
    )

    await waitFor(() => expect(screen.getByTestId('title')).toHaveTextContent('Forecasts'))
    await waitFor(() => expect(screen.getByTestId('items')).toHaveTextContent('2'))
    expect(screen.getByTestId('page-size')).toHaveTextContent('50')
    expect(screen.getByTestId('density')).toHaveTextContent('compact')
    expect(screen.getByTestId('summary-visible')).toHaveTextContent('true')
    expect(adapter.getData).toHaveBeenCalledWith(
      'WeatherForecasts',
      expect.objectContaining({ page: 1, pageSize: 50, search: null }),
      expect.objectContaining({ signal: expect.anything() }),
    )
  })
})
