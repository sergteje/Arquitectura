import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { DataGrid, DataGridToolbar, type GridQueryState } from '@/components/data-grid'
import type { DataTableRestAdapter } from '@/components/data-grid/adapters/rest/dataTableRestAdapter'
import type { GridDataResponse, GridDefinition, GridExportStatus } from '@/components/data-grid/types'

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
  columns: [{
    key: 'Summary',
    title: 'Summary',
    description: null,
    dataType: 'string',
    renderer: 'text',
    format: null,
    defaultVisible: true,
    order: 1,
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
  }],
}

const data: GridDataResponse = {
  items: [],
  page: 1,
  pageSize: 20,
  totalCount: 0,
  totalPages: 0,
  hasNextPage: false,
  hasPreviousPage: false,
}

const processing: GridExportStatus = {
  requestId: 'req-1',
  status: 'Processing',
  fileName: null,
  downloadUrl: null,
  error: null,
}
const completed: GridExportStatus = {
  ...processing,
  status: 'Completed',
  fileName: 'forecasts.csv',
  downloadUrl: '/api/datatable/exports/req-1/download',
}

function setup(initialQuery?: Partial<GridQueryState>) {
  const adapter = {
    createExport: vi.fn().mockResolvedValue({
      requestId: 'req-1',
      message: 'Export started',
      downloadUrl: null,
      fileName: null,
    }),
    getExportStatus: vi.fn().mockResolvedValue(completed),
  }
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false, retryDelay: 10 }, mutations: { retry: false } },
  })
  render(
    <QueryClientProvider client={queryClient}>
      <DataGrid
        tableKey="WeatherForecasts"
        definition={definition}
        data={data}
        adapter={adapter as unknown as DataTableRestAdapter}
        initialQuery={initialQuery}
        persistence={false}
      >
        <DataGridToolbar showViews={false} />
      </DataGrid>
    </QueryClientProvider>,
  )
  return { adapter, user: userEvent.setup() }
}

function setupSelection({ supported = true, malformed = false }: { supported?: boolean; malformed?: boolean } = {}) {
  const remoteDefinition: GridDefinition = {
    ...definition,
    columns: [
      {
        ...definition.columns[0],
        key: 'Id', title: 'ID', dataType: 'integer', renderer: 'number', order: 0,
        allowedOperators: ['equals', 'in'], metadata: supported ? { selectedExportKey: true } : null,
      },
      ...definition.columns,
    ],
  }
  const adapter = {
    getData: vi.fn().mockImplementation((_key: string, request: { page: number }) => Promise.resolve({
      ...data, page: request.page, totalCount: 3, totalPages: 2,
      hasNextPage: request.page === 1, hasPreviousPage: request.page === 2,
      items: request.page === 1 ? [
        { Id: malformed ? null : 11, Summary: 'One' },
        { Id: 22, Summary: 'Two' },
      ] : [{ Id: 33, Summary: 'Three' }],
    })),
    createExport: vi.fn().mockResolvedValue({
      requestId: 'req-1', message: 'Export started', downloadUrl: null, fileName: null,
    }),
    getExportStatus: vi.fn().mockResolvedValue(completed),
  }
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(
    <QueryClientProvider client={queryClient}>
      <DataGrid tableKey="WeatherForecasts" definition={remoteDefinition}
        adapter={adapter as unknown as DataTableRestAdapter} persistence={false} showViews={false}
        initialQuery={{ pageSize: 20, search: 'warm' }} />
    </QueryClientProvider>,
  )
  return { adapter, user: userEvent.setup() }
}

describe('contextual export', () => {
  it('exports selected IDs from two pages and keeps the existing job status on clear', async () => {
    const { user, adapter } = setupSelection()
    const first = await screen.findByLabelText('Seleccionar fila 11')
    await waitFor(() => expect(first).toBeEnabled())
    await user.click(first)
    await user.click(screen.getByRole('button', { name: 'Página siguiente' }))
    const second = await screen.findByLabelText('Seleccionar fila 33')
    await waitFor(() => expect(second).toBeEnabled())
    await user.click(second)
    expect(screen.getByText('2 seleccionadas', { exact: true })).toBeVisible()

    await user.click(screen.getByRole('button', { name: 'Exportar', exact: true }))
    await user.click(screen.getByRole('menuitem', { name: 'Exportar filas seleccionadas (CSV)', exact: true }))
    expect(adapter.createExport).toHaveBeenCalledOnce()
    expect(adapter.createExport.mock.calls[0][1]).toMatchObject({
      format: 'csv', allFiltered: true, page: 1, search: 'warm',
      filters: [{ id: 'Id', operator: 'in', value: [11, 33] }],
    })
    await screen.findByText('Exportación lista: forecasts.csv')
    await user.click(screen.getByRole('button', { name: 'Borrar selección' }))
    expect(screen.getByText('Exportación lista: forecasts.csv')).toBeVisible()
    await user.click(screen.getByRole('button', { name: 'Exportar', exact: true }))
    expect(screen.queryByRole('menuitem', { name: 'Exportar filas seleccionadas (CSV)' })).not.toBeInTheDocument()
  })

  it('offers the selected all-matching Excel export without injecting IDs', async () => {
    const { user, adapter } = setupSelection()
    const first = await screen.findByLabelText('Seleccionar fila 11')
    await waitFor(() => expect(first).toBeEnabled())
    await user.click(first)
    await user.click(screen.getByRole('button', { name: 'Seleccionar todas las 3 filas coincidentes' }))
    await user.click(screen.getByRole('button', { name: 'Exportar', exact: true }))
    await user.click(screen.getByRole('menuitem', { name: 'Exportar filas coincidentes seleccionadas (Excel)', exact: true }))
    expect(adapter.createExport.mock.calls[0][1]).toMatchObject({
      format: 'xlsx', allFiltered: true, search: 'warm', filters: [],
    })
    await user.clear(screen.getByLabelText('Buscar', { exact: true }))
    await user.type(screen.getByLabelText('Buscar', { exact: true }), 'new search')
    await user.click(screen.getByRole('button', { name: 'Exportar', exact: true }))
    expect(screen.queryByRole('menuitem', { name: 'Exportar filas coincidentes seleccionadas (Excel)' })).not.toBeInTheDocument()
  })

  it.each([{ supported: false, malformed: false }, { supported: true, malformed: true }])(
    'disables selected export for unsupported or malformed identities (%j)', async options => {
      const { user, adapter } = setupSelection(options)
      const row = await screen.findByLabelText(options.malformed ? 'Seleccionar fila __unexportable_row_0' : 'Seleccionar fila 11')
      await waitFor(() => expect(row).toBeEnabled())
      await user.click(row)
      await user.click(screen.getByRole('button', { name: 'Exportar', exact: true }))
      const selected = screen.getByRole('menuitem', { name: 'Exportar filas seleccionadas (Excel)' })
      expect(selected).toBeDisabled()
      expect(screen.getByText(options.malformed
        ? 'Algunas filas seleccionadas no tienen un identificador único válido.'
        : 'Esta tabla no define un identificador válido para exportar seleccionados.')).toBeVisible()
      await user.click(selected)
      expect(adapter.createExport).not.toHaveBeenCalled()
    },
  )
})

describe('grid export semantics and polling', () => {
  it('disables grouped-page export and sends an explicitly ungrouped all-filtered request', async () => {
    const filterGroup = {
      operator: 'and' as const,
      filters: [{ id: 'Summary', operator: 'contains', value: 'rain' }],
      groups: [],
    }
    const { user, adapter } = setup({ groupBy: ['Summary'], search: 'warm', filterGroup })

    await user.click(screen.getByRole('button', { name: 'Exportar' }))
    const pageOption = screen.getByRole('menuitem', { name: 'Exportar página actual (desagrupar primero)' })
    expect(pageOption).toBeDisabled()
    await user.click(pageOption)
    expect(adapter.createExport).not.toHaveBeenCalled()

    await user.click(screen.getByRole('menuitem', { name: 'Exportar todas las filas filtradas (sin agrupar)' }))
    await waitFor(() => expect(adapter.createExport).toHaveBeenCalledOnce())
    expect(adapter.createExport).toHaveBeenCalledWith(
      'WeatherForecasts',
      expect.objectContaining({ allFiltered: true, search: 'warm', filterGroup }),
    )
    expect(adapter.createExport.mock.calls[0][1]).not.toHaveProperty('groupBy')
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Exportación lista'))

    await user.selectOptions(screen.getByRole('combobox', { name: 'Agrupar por' }), '')
    await user.click(screen.getByRole('button', { name: 'Exportar' }))
    const flatPage = screen.getByRole('menuitem', { name: 'Exportar página actual' })
    expect(flatPage).toBeEnabled()
    await user.click(flatPage)
    await waitFor(() => expect(adapter.createExport).toHaveBeenCalledTimes(2))
    expect(adapter.createExport.mock.calls[1][1]).toMatchObject({ allFiltered: false, page: 1 })
    expect(adapter.createExport.mock.calls[1][1]).not.toHaveProperty('groupBy')
  })

  it('requests Excel with the same scope and preserves the grouped-page guard', async () => {
    const { user, adapter } = setup({ groupBy: ['Summary'], search: 'warm' })
    adapter.getExportStatus.mockResolvedValue({ ...completed, fileName: 'forecasts.xlsx' })
    await user.click(screen.getByRole('button', { name: 'Exportar', exact: true }))
    const disabledPage = screen.getByRole('menuitem', { name: 'Exportar página actual (Excel, desagrupar primero)' })
    expect(disabledPage).toBeDisabled()
    await user.click(disabledPage)
    expect(adapter.createExport).not.toHaveBeenCalled()
    await user.click(screen.getByRole('menuitem', { name: 'Exportar todas las filas filtradas (Excel, sin agrupar)' }))
    await waitFor(() => expect(adapter.createExport).toHaveBeenCalledOnce())
    expect(adapter.createExport.mock.calls[0][1]).toMatchObject({ format: 'xlsx', allFiltered: true, search: 'warm' })
    expect(adapter.createExport.mock.calls[0][1]).not.toHaveProperty('groupBy')
    expect(await screen.findByRole('button', { name: 'Descargar Excel' })).toBeVisible()

    await user.selectOptions(screen.getByRole('combobox', { name: 'Agrupar por' }), '')
    await user.click(screen.getByRole('button', { name: 'Exportar', exact: true }))
    await user.click(screen.getByRole('menuitem', { name: 'Exportar página actual (Excel)', exact: true }))
    await waitFor(() => expect(adapter.createExport).toHaveBeenCalledTimes(2))
    expect(adapter.createExport.mock.calls[1][1]).toMatchObject({ format: 'xlsx', allFiltered: false, page: 1 })
  })

  it('recovers automatically from the first status failure before resuming polling', async () => {
    const { user, adapter } = setup()
    adapter.getExportStatus
      .mockRejectedValueOnce(new Error('Network unavailable'))
      .mockResolvedValueOnce(processing)
      .mockResolvedValueOnce(completed)

    await user.click(screen.getByRole('button', { name: 'Exportar' }))
    await user.click(screen.getByRole('menuitem', { name: 'Exportar página actual' }))
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Exportando'))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Descargar CSV' })).toBeVisible(), { timeout: 2500 })
    expect(adapter.getExportStatus).toHaveBeenCalledTimes(3)
    expect(adapter.createExport).toHaveBeenCalledOnce()
  })

  it('pauses after bounded retry failures despite stale processing data and lets the user retry the same job', async () => {
    const { user, adapter } = setup()
    adapter.getExportStatus
      .mockResolvedValueOnce(processing)
      .mockRejectedValue(new Error('Status unavailable'))

    await user.click(screen.getByRole('button', { name: 'Exportar' }))
    await user.click(screen.getByRole('menuitem', { name: 'Exportar página actual' }))
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Exportando'))
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('No se pudo consultar el estado de la exportación: Se ha producido un error.'), { timeout: 2500 })
    expect(adapter.getExportStatus).toHaveBeenCalledTimes(4)
    expect(screen.getByText('Status unavailable')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Descargar CSV' })).not.toBeInTheDocument()

    await new Promise((resolve) => setTimeout(resolve, 1200))
    expect(adapter.getExportStatus).toHaveBeenCalledTimes(4)
    adapter.getExportStatus.mockResolvedValue(completed)
    await user.click(screen.getByRole('button', { name: 'Reintentar consulta de exportación' }))
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Exportación lista: forecasts.csv'))
    expect(adapter.getExportStatus).toHaveBeenCalledTimes(5)
    expect(adapter.getExportStatus).toHaveBeenLastCalledWith('req-1', expect.objectContaining({ signal: expect.anything() }))
    expect(adapter.createExport).toHaveBeenCalledOnce()
    expect(screen.queryByRole('button', { name: 'Reintentar consulta de exportación' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Descargar CSV' })).toBeVisible()
  })
})
