import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { WeatherList } from '@/pages/WeatherList'
import { weatherRendererRegistry } from '@/components/weather/weatherRendererRegistry'
import { WeatherTemperatureRenderer } from '@/components/weather/weatherRenderers'
import { DataTableRestAdapter } from '@/components/data-grid/adapters/rest/dataTableRestAdapter'
import { weatherApi } from '@/services/weatherApi'
import type { GridDataResponse, GridDefinition } from '@/components/data-grid/types'

const definition: GridDefinition = {
  tableKey: 'WeatherForecasts',
  title: 'Pronósticos del tiempo',
  description: 'Pronósticos registrados',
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
    export: false,
  },
  columns: [
    {
      key: 'Id',
      title: 'ID',
      description: null,
      dataType: 'integer',
      renderer: 'number',
      format: null,
      defaultVisible: false,
      order: 1,
      width: 80,
      minWidth: 60,
      maxWidth: 120,
      alignment: 'right',
      sortable: true,
      filterable: false,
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
      key: 'Date',
      title: 'Fecha',
      description: null,
      dataType: 'date',
      renderer: 'date',
      format: null,
      defaultVisible: true,
      order: 2,
      width: 130,
      minWidth: 100,
      maxWidth: 200,
      alignment: 'left',
      sortable: true,
      filterable: true,
      searchable: false,
      resizable: true,
      reorderable: true,
      pinnable: true,
      alwaysVisible: false,
      filterType: 'daterange',
      allowedOperators: ['equals', 'before', 'after', 'between', 'isToday', 'isThisMonth'],
      defaultValue: null,
      metadata: null,
    },
    {
      key: 'TemperatureC',
      title: 'Temperatura (°C)',
      description: null,
      dataType: 'number',
      renderer: 'number',
      format: null,
      defaultVisible: true,
      order: 3,
      width: 140,
      minWidth: 100,
      maxWidth: 220,
      alignment: 'right',
      sortable: true,
      filterable: true,
      searchable: false,
      resizable: true,
      reorderable: true,
      pinnable: true,
      alwaysVisible: false,
      filterType: null,
      allowedOperators: ['equals', 'greaterThan', 'lessThan', 'between'],
      defaultValue: null,
      metadata: null,
    },
    {
      key: 'Summary',
      title: 'Resumen',
      description: null,
      dataType: 'string',
      renderer: 'text',
      format: null,
      defaultVisible: true,
      order: 4,
      width: 220,
      minWidth: 140,
      maxWidth: 400,
      alignment: 'left',
      sortable: true,
      filterable: true,
      searchable: true,
      resizable: true,
      reorderable: true,
      pinnable: true,
      alwaysVisible: false,
      filterType: 'select',
      allowedOperators: ['equals', 'notEquals', 'contains', 'isEmpty', 'isNotEmpty'],
      defaultValue: null,
      metadata: { options: [{ value: 'Sunny', label: 'Sunny' }] },
    },
  ],
}

const data: GridDataResponse = {
  items: [
    {
      Id: 7,
      Date: '2026-12-20T00:00:00',
      TemperatureC: 25,
      Summary: 'Sunny day',
      __version: '000000000000ABCD',
    },
  ],
  page: 1,
  pageSize: 20,
  totalCount: 1,
  totalPages: 1,
  hasNextPage: false,
  hasPreviousPage: false,
}

describe('WeatherList migration', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('registers per-column weather renderers overriding semantic renderer ids', () => {
    expect(weatherRendererRegistry.resolve('number', 'Id')).not.toBe(
      weatherRendererRegistry.resolve('number', 'TemperatureC'),
    )
    expect(weatherRendererRegistry.resolve('number', 'TemperatureC')).toBe(
      WeatherTemperatureRenderer,
    )
  })

  it('renders server grid data with weather renderers, stats and row actions', async () => {
    vi.spyOn(DataTableRestAdapter.prototype, 'getDefinition').mockResolvedValue(definition)
    vi.spyOn(DataTableRestAdapter.prototype, 'getPreferences').mockResolvedValue({
      schemaVersion: 1,
      revision: 0,
      updatedAt: null,
      preferences: null,
    })
    vi.spyOn(DataTableRestAdapter.prototype, 'getData').mockResolvedValue(data)
    vi.spyOn(DataTableRestAdapter.prototype, 'listViews').mockResolvedValue([])
    const deleteSpy = vi.spyOn(weatherApi, 'delete').mockResolvedValue(undefined)
    const onCreate = vi.fn()
    const onEdit = vi.fn()
    const user = userEvent.setup()
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
    })

    render(
      <QueryClientProvider client={queryClient}>
        <WeatherList onCreate={onCreate} onEdit={onEdit} />
      </QueryClientProvider>,
    )

    await waitFor(() =>
      expect(screen.getByRole('heading', { name: 'Pronósticos del tiempo' })).toBeInTheDocument(),
    )
    await waitFor(() => expect(screen.getByText('Sunny day')).toBeInTheDocument())
    const table = screen.getByRole('table')
    expect(within(table).getByText('#7')).toBeInTheDocument()
    expect(within(table).getByText(/25°C/)).toBeInTheDocument()
    expect(within(table).getByText(/77°F/)).toBeInTheDocument()
    expect(screen.getByText('Total')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Editar' }))
    expect(onEdit).toHaveBeenCalledWith({
      id: 7,
      date: '2026-12-20',
      temperatureC: 25,
      temperatureF: 77,
      summary: 'Sunny day',
      version: '000000000000ABCD',
    })

    await user.click(screen.getByRole('button', { name: 'Crear' }))
    expect(onCreate).toHaveBeenCalledTimes(1)

    await user.click(screen.getByRole('button', { name: 'Eliminar' }))
    const dialog = await screen.findByRole('alertdialog')
    await user.click(within(dialog).getByRole('button', { name: 'Eliminar' }))
    await waitFor(() => expect(deleteSpy).toHaveBeenCalledWith(7, '000000000000ABCD', expect.any(Number)))
  })

  it.each([404, 409])('refreshes the grid after a rejected delete (%s) without retrying it', async (status) => {
    vi.spyOn(DataTableRestAdapter.prototype, 'getDefinition').mockResolvedValue(definition)
    vi.spyOn(DataTableRestAdapter.prototype, 'getPreferences').mockResolvedValue({
      schemaVersion: 1, revision: 0, updatedAt: null, preferences: null,
    })
    const getData = vi.spyOn(DataTableRestAdapter.prototype, 'getData').mockResolvedValue(data)
    vi.spyOn(DataTableRestAdapter.prototype, 'listViews').mockResolvedValue([])
    const deleted = vi.spyOn(weatherApi, 'delete').mockRejectedValue(Object.assign(new Error('Rejected'), { status }))
    const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
    const user = userEvent.setup()
    render(
      <QueryClientProvider client={client}>
        <WeatherList onCreate={vi.fn()} onEdit={vi.fn()} />
      </QueryClientProvider>,
    )
    await screen.findByText('Sunny day')
    const before = getData.mock.calls.length
    await user.click(screen.getByRole('button', { name: 'Eliminar' }))
    const dialog = await screen.findByRole('alertdialog')
    await user.click(within(dialog).getByRole('button', { name: 'Eliminar' }))
    await waitFor(() => expect(getData.mock.calls.length).toBeGreaterThan(before))
    expect(deleted).toHaveBeenCalledTimes(1)
    expect(deleted).toHaveBeenCalledWith(7, '000000000000ABCD', expect.any(Number))
  })
})
