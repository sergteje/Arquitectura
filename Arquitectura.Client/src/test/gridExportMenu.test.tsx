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
    const first = await screen.findByLabelText('Select row 11')
    await waitFor(() => expect(first).toBeEnabled())
    await user.click(first)
    await user.click(screen.getByRole('button', { name: 'Next page' }))
    const second = await screen.findByLabelText('Select row 33')
    await waitFor(() => expect(second).toBeEnabled())
    await user.click(second)
    expect(screen.getByText('2 selected', { exact: true })).toBeVisible()

    await user.click(screen.getByRole('button', { name: 'Export', exact: true }))
    await user.click(screen.getByRole('menuitem', { name: 'Export selected rows (CSV)', exact: true }))
    expect(adapter.createExport).toHaveBeenCalledOnce()
    expect(adapter.createExport.mock.calls[0][1]).toMatchObject({
      format: 'csv', allFiltered: true, page: 1, search: 'warm',
      filters: [{ id: 'Id', operator: 'in', value: [11, 33] }],
    })
    await screen.findByText('Export ready: forecasts.csv')
    await user.click(screen.getByRole('button', { name: 'Clear selection' }))
    expect(screen.getByText('Export ready: forecasts.csv')).toBeVisible()
    await user.click(screen.getByRole('button', { name: 'Export', exact: true }))
    expect(screen.queryByRole('menuitem', { name: 'Export selected rows (CSV)' })).not.toBeInTheDocument()
  })

  it('offers the selected all-matching Excel export without injecting IDs', async () => {
    const { user, adapter } = setupSelection()
    const first = await screen.findByLabelText('Select row 11')
    await waitFor(() => expect(first).toBeEnabled())
    await user.click(first)
    await user.click(screen.getByRole('button', { name: 'Select all 3 matching' }))
    await user.click(screen.getByRole('button', { name: 'Export', exact: true }))
    await user.click(screen.getByRole('menuitem', { name: 'Export selected matches (Excel)', exact: true }))
    expect(adapter.createExport.mock.calls[0][1]).toMatchObject({
      format: 'xlsx', allFiltered: true, search: 'warm', filters: [],
    })
    await user.clear(screen.getByLabelText('Search', { exact: true }))
    await user.type(screen.getByLabelText('Search', { exact: true }), 'new search')
    await user.click(screen.getByRole('button', { name: 'Export', exact: true }))
    expect(screen.queryByRole('menuitem', { name: 'Export selected matches (Excel)' })).not.toBeInTheDocument()
  })

  it.each([{ supported: false, malformed: false }, { supported: true, malformed: true }])(
    'disables selected export for unsupported or malformed identities (%j)', async options => {
      const { user, adapter } = setupSelection(options)
      const row = await screen.findByLabelText(options.malformed ? 'Select row __unexportable_row_0' : 'Select row 11')
      await waitFor(() => expect(row).toBeEnabled())
      await user.click(row)
      await user.click(screen.getByRole('button', { name: 'Export', exact: true }))
      const selected = screen.getByRole('menuitem', { name: 'Export selected rows (Excel)' })
      expect(selected).toBeDisabled()
      expect(screen.getByText(options.malformed
        ? 'Some selected rows do not have a valid unique identity.'
        : 'This grid does not declare a supported selection identity.')).toBeVisible()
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

    await user.click(screen.getByRole('button', { name: 'Export' }))
    const pageOption = screen.getByRole('menuitem', { name: 'Export current page (ungroup first)' })
    expect(pageOption).toBeDisabled()
    await user.click(pageOption)
    expect(adapter.createExport).not.toHaveBeenCalled()

    await user.click(screen.getByRole('menuitem', { name: 'Export all filtered rows (ungrouped)' }))
    await waitFor(() => expect(adapter.createExport).toHaveBeenCalledOnce())
    expect(adapter.createExport).toHaveBeenCalledWith(
      'WeatherForecasts',
      expect.objectContaining({ allFiltered: true, search: 'warm', filterGroup }),
    )
    expect(adapter.createExport.mock.calls[0][1]).not.toHaveProperty('groupBy')
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Export ready'))

    await user.selectOptions(screen.getByRole('combobox', { name: 'Group by' }), '')
    await user.click(screen.getByRole('button', { name: 'Export' }))
    const flatPage = screen.getByRole('menuitem', { name: 'Export current page' })
    expect(flatPage).toBeEnabled()
    await user.click(flatPage)
    await waitFor(() => expect(adapter.createExport).toHaveBeenCalledTimes(2))
    expect(adapter.createExport.mock.calls[1][1]).toMatchObject({ allFiltered: false, page: 1 })
    expect(adapter.createExport.mock.calls[1][1]).not.toHaveProperty('groupBy')
  })

  it('requests Excel with the same scope and preserves the grouped-page guard', async () => {
    const { user, adapter } = setup({ groupBy: ['Summary'], search: 'warm' })
    adapter.getExportStatus.mockResolvedValue({ ...completed, fileName: 'forecasts.xlsx' })
    await user.click(screen.getByRole('button', { name: 'Export', exact: true }))
    const disabledPage = screen.getByRole('menuitem', { name: 'Export current page (Excel, ungroup first)' })
    expect(disabledPage).toBeDisabled()
    await user.click(disabledPage)
    expect(adapter.createExport).not.toHaveBeenCalled()
    await user.click(screen.getByRole('menuitem', { name: 'Export all filtered rows (Excel, ungrouped)' }))
    await waitFor(() => expect(adapter.createExport).toHaveBeenCalledOnce())
    expect(adapter.createExport.mock.calls[0][1]).toMatchObject({ format: 'xlsx', allFiltered: true, search: 'warm' })
    expect(adapter.createExport.mock.calls[0][1]).not.toHaveProperty('groupBy')
    expect(await screen.findByRole('button', { name: 'Download Excel' })).toBeVisible()

    await user.selectOptions(screen.getByRole('combobox', { name: 'Group by' }), '')
    await user.click(screen.getByRole('button', { name: 'Export', exact: true }))
    await user.click(screen.getByRole('menuitem', { name: 'Export current page (Excel)', exact: true }))
    await waitFor(() => expect(adapter.createExport).toHaveBeenCalledTimes(2))
    expect(adapter.createExport.mock.calls[1][1]).toMatchObject({ format: 'xlsx', allFiltered: false, page: 1 })
  })

  it('recovers automatically from the first status failure before resuming polling', async () => {
    const { user, adapter } = setup()
    adapter.getExportStatus
      .mockRejectedValueOnce(new Error('Network unavailable'))
      .mockResolvedValueOnce(processing)
      .mockResolvedValueOnce(completed)

    await user.click(screen.getByRole('button', { name: 'Export' }))
    await user.click(screen.getByRole('menuitem', { name: 'Export current page' }))
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Export in progress'))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Download CSV' })).toBeVisible(), { timeout: 2500 })
    expect(adapter.getExportStatus).toHaveBeenCalledTimes(3)
    expect(adapter.createExport).toHaveBeenCalledOnce()
  })

  it('pauses after bounded retry failures despite stale processing data and lets the user retry the same job', async () => {
    const { user, adapter } = setup()
    adapter.getExportStatus
      .mockResolvedValueOnce(processing)
      .mockRejectedValue(new Error('Status unavailable'))

    await user.click(screen.getByRole('button', { name: 'Export' }))
    await user.click(screen.getByRole('menuitem', { name: 'Export current page' }))
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Export in progress'))
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Unable to retrieve export status: Status unavailable'), { timeout: 2500 })
    expect(adapter.getExportStatus).toHaveBeenCalledTimes(4)
    expect(screen.queryByRole('button', { name: 'Download CSV' })).not.toBeInTheDocument()

    await new Promise((resolve) => setTimeout(resolve, 1200))
    expect(adapter.getExportStatus).toHaveBeenCalledTimes(4)
    adapter.getExportStatus.mockResolvedValue(completed)
    await user.click(screen.getByRole('button', { name: 'Retry export status' }))
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Export ready: forecasts.csv'))
    expect(adapter.getExportStatus).toHaveBeenCalledTimes(5)
    expect(adapter.getExportStatus).toHaveBeenLastCalledWith('req-1', expect.objectContaining({ signal: expect.anything() }))
    expect(adapter.createExport).toHaveBeenCalledOnce()
    expect(screen.queryByRole('button', { name: 'Retry export status' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Download CSV' })).toBeVisible()
  })
})
