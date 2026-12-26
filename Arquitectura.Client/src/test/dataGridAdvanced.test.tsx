import type { ReactNode } from 'react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import {
  DataGrid,
  DataGridPagination,
  DataGridTable,
  DataGridToolbar,
  gridQueryKeys,
  useDataGridContext,
} from '@/components/data-grid'
import { weatherRendererRegistry } from '@/components/weather/weatherRendererRegistry'
import type { DataTableRestAdapter } from '@/components/data-grid/adapters/rest/dataTableRestAdapter'
import type {
  GridDataResponse,
  GridDefinition,
  GridFilterGroup,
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
    {
      key: 'Date',
      title: 'Date',
      description: null,
      dataType: 'date',
      renderer: 'date',
      format: null,
      defaultVisible: true,
      order: 3,
      width: 140,
      minWidth: 100,
      maxWidth: 260,
      alignment: null,
      sortable: true,
      filterable: true,
      searchable: false,
      resizable: true,
      reorderable: true,
      pinnable: true,
      alwaysVisible: false,
      filterType: null,
      allowedOperators: ['equals', 'between'],
      defaultValue: null,
      metadata: null,
    },
  ],
}

const data: GridDataResponse = {
  items: [
    { Id: 1, Summary: 'Warm', Date: '2026-12-20' },
    { Id: 2, Summary: 'Cold', Date: '2026-12-21' },
  ],
  page: 1,
  pageSize: 20,
  totalCount: 2,
  totalPages: 1,
  hasNextPage: false,
  hasPreviousPage: false,
}

function renderWithClient(ui: ReactNode) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  })
  return render(<QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>)
}

function Probe() {
  const grid = useDataGridContext()
  return (
    <div data-testid="probe">
      {JSON.stringify({
        order: grid.visual.columnOrder,
        pinning: grid.visual.columnPinning,
        sizing: grid.visual.columnSizing,
        search: grid.query.search,
        density: grid.visual.density,
        visibility: grid.visual.columnVisibility,
        selected: grid.selectedRowIds,
        groupBy: grid.query.groupBy,
      })}
    </div>
  )
}

describe('DataGrid advanced controls', () => {
  it('reorders and pins columns from the column menu', async () => {
    const user = userEvent.setup()
    renderWithClient(
      <DataGrid definition={definition} data={data}>
        <Probe />
        <DataGridToolbar showViews={false} showExport={false} />
        <DataGridTable />
      </DataGrid>,
    )

    await user.click(screen.getByRole('button', { name: 'Columns' }))
    await user.click(screen.getByRole('button', { name: 'Move Summary left' }))
    expect(screen.getByTestId('probe')).toHaveTextContent(
      '"order":["Summary","Id","Date"]',
    )

    await user.click(screen.getByRole('button', { name: 'Move Summary right' }))
    expect(screen.getByTestId('probe')).toHaveTextContent(
      '"order":["Id","Summary","Date"]',
    )

    await user.selectOptions(screen.getByLabelText('Pin Summary'), 'left')
    expect(screen.getByTestId('probe')).toHaveTextContent('"pinning":{"left":["Summary"],"right":[]}')
    await user.selectOptions(screen.getByLabelText('Pin Summary'), 'right')
    expect(screen.getByTestId('probe')).toHaveTextContent('"pinning":{"left":[],"right":["Summary"]}')
    await user.selectOptions(screen.getByLabelText('Pin Summary'), '')
    expect(screen.getByTestId('probe')).toHaveTextContent('"pinning":{"left":[],"right":[]}')
  })

  it('resizes columns with the keyboard resize separator', () => {
    renderWithClient(
      <DataGrid definition={definition} data={data}>
        <Probe />
        <DataGridTable />
      </DataGrid>,
    )

    const resizer = screen.getByRole('separator', { name: 'Resize Summary' })
    expect(resizer).toHaveAttribute('aria-valuenow', '160')

    fireEvent.keyDown(resizer, { key: 'ArrowRight' })
    expect(screen.getByTestId('probe')).toHaveTextContent('"Summary":170')
    expect(resizer).toHaveAttribute('aria-valuenow', '170')

    fireEvent.keyDown(resizer, { key: 'ArrowLeft' })
    expect(screen.getByTestId('probe')).toHaveTextContent('"Summary":160')

    fireEvent.keyDown(resizer, { key: 'ArrowRight', shiftKey: true })
    expect(screen.getByTestId('probe')).toHaveTextContent('"Summary":170')
  })

  it('renders bulk actions only while rows are selected', async () => {
    const user = userEvent.setup()
    renderWithClient(
      <DataGrid
        definition={definition}
        data={data}
        bulkActions={(selection) => (
          <button type="button">Delete {selection.count} selected</button>
        )}
      />,
    )

    expect(screen.queryByRole('region', { name: 'Bulk actions' })).not.toBeInTheDocument()
    await user.click(screen.getByLabelText('Select all rows on page'))
    expect(screen.getByRole('region', { name: 'Bulk actions' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Delete 2 selected' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Clear selection/ }))
    expect(screen.queryByRole('region', { name: 'Bulk actions' })).not.toBeInTheDocument()
  })

  it.each([false, true])('creates and applies views from the views menu (nested: %s)', async (nested) => {
    const user = userEvent.setup()
    const filterGroup: GridFilterGroup = {
      operator: 'or',
      filters: [{ id: 'Summary', operator: 'contains', value: 'sun' }],
      groups: [{
        operator: 'and',
        filters: [{ id: 'Summary', operator: 'contains', value: 'wind' }],
        groups: [],
      }],
    }
    const warmView: GridView = {
      id: 1,
      tableKey: 'WeatherForecasts',
      name: 'Warm',
      description: null,
      configuration: {
        schemaVersion: 1,
        ...(nested ? { filterGroup } : {}),
        search: 'sun',
        density: 'compact',
        columns: [
          { key: 'Summary', visible: false, order: 0, width: 160, pinned: null },
          { key: 'Id', visible: true, order: 1, width: 80, pinned: null },
          { key: 'Date', visible: true, order: 2, width: 140, pinned: null },
        ],
      },
      isDefault: false,
      isShared: false,
      isOwner: true,
      createdAt: null,
      updatedAt: null,
    }
    const adapter = {
      listViews: vi.fn().mockResolvedValue([warmView]),
      createView: vi.fn().mockResolvedValue({ ...warmView, id: 2, name: 'Saved view' }),
      updateView: vi.fn().mockResolvedValue({ ...warmView, name: 'Warm 2' }),
      deleteView: vi.fn().mockResolvedValue(undefined),
      setDefaultView: vi.fn().mockResolvedValue({ ...warmView, isDefault: true }),
    } as unknown as DataTableRestAdapter

    renderWithClient(
      <DataGrid
        tableKey="WeatherForecasts"
        definition={definition}
        data={data}
        adapter={adapter}
      >
        <Probe />
        <DataGridToolbar showExport={false} />
      </DataGrid>,
    )

    await user.click(screen.getByRole('button', { name: 'Views' }))
    const dialog = await screen.findByRole('dialog', { name: 'Views' })
    await waitFor(() =>
      expect(screen.getByRole('button', { name: 'Apply view Warm' })).toBeInTheDocument(),
    )

    await user.click(screen.getByRole('button', { name: 'Apply view Warm' }))
    expect(screen.getByTestId('probe')).toHaveTextContent('"search":"sun"')
    expect(screen.getByTestId('probe')).toHaveTextContent('"density":"compact"')
    expect(screen.getByTestId('probe')).toHaveTextContent('"Summary":false')

    await user.type(screen.getByLabelText('New view name'), 'Saved view')
    expect(screen.getByLabelText('Share view')).toBeEnabled()
    await user.click(screen.getByRole('button', { name: 'Save view' }))
    await waitFor(() => expect(adapter.createView).toHaveBeenCalled())
    const [, createRequest] = (adapter.createView as ReturnType<typeof vi.fn>).mock.calls[0]
    expect(createRequest).toMatchObject({
      name: 'Saved view',
      isShared: false,
      configuration: {
        schemaVersion: 1,
        search: 'sun',
        density: 'compact',
      },
    })
    if (nested) {
      expect(createRequest.configuration.filterGroup).toEqual(filterGroup)
    } else {
      expect(createRequest.configuration).not.toHaveProperty('filterGroup')
    }

    await user.click(screen.getByRole('button', { name: 'Rename view Warm' }))
    const renameInput = screen.getByLabelText('Rename view Warm')
    await user.clear(renameInput)
    await user.type(renameInput, 'Warm 2')
    await user.click(screen.getByRole('button', { name: 'Save name' }))
    await waitFor(() => expect(adapter.updateView).toHaveBeenCalled())
    expect(adapter.updateView).toHaveBeenCalledWith(
      'WeatherForecasts',
      1,
      expect.objectContaining({ name: 'Warm 2', isShared: false }),
    )

    await user.click(screen.getByRole('button', { name: 'Set Warm as default' }))
    await waitFor(() => expect(adapter.setDefaultView).toHaveBeenCalledWith('WeatherForecasts', 1))

    await user.click(screen.getByRole('button', { name: 'Delete view Warm' }))
    await waitFor(() => expect(adapter.deleteView).toHaveBeenCalledWith('WeatherForecasts', 1))
    expect(dialog).toBeInTheDocument()
  })

  it('expands reusable tree rows with the keyboard without changing the root pagination and selection', async () => {
    const user = userEvent.setup()
    type TreeRow = { Id: number; Summary: string; children?: TreeRow[] }
    const root: TreeRow = {
      Id: 1,
      Summary: 'Warm',
      children: [{ Id: 4, Summary: 'Child', children: [{ Id: 5, Summary: 'Grandchild' }] }],
    }
    renderWithClient(
      <DataGrid
        definition={definition}
        data={{ ...data, items: [root, { Id: 2, Summary: 'Cold' }] }}
        getChildRows={(row) => row.children}
        persistence={false}
      >
        <DataGridTable />
        <DataGridPagination />
      </DataGrid>,
    )

    const toggleRoot = screen.getByRole('button', { name: 'Expand row 1' })
    expect(toggleRoot).toHaveAttribute('aria-expanded', 'false')
    expect(screen.queryByText('Child')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Expand row 2' })).not.toBeInTheDocument()

    toggleRoot.focus()
    await user.keyboard('{Enter}')
    expect(toggleRoot).toHaveFocus()
    expect(toggleRoot).toHaveAttribute('aria-expanded', 'true')
    expect(screen.getByText('Child')).toBeInTheDocument()
    expect(screen.queryByText('Grandchild')).not.toBeInTheDocument()
    expect(screen.getAllByRole('checkbox', { name: /^Select row / })).toHaveLength(2)
    expect(screen.getByText('Page 1 of 1')).toBeInTheDocument()
    expect(screen.getByText('2 rows')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Expand row 4' }))
    expect(screen.getByText('Grandchild')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Expand row 5' })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Collapse row 1' }))
    expect(toggleRoot).toHaveAttribute('aria-expanded', 'false')
    expect(screen.queryByText('Child')).not.toBeInTheDocument()
    expect(screen.queryByText('Grandchild')).not.toBeInTheDocument()
    expect(screen.getByText('Cold')).toBeInTheDocument()
  })

  it('does not interpret child data for a flat grid that has not opted in', () => {
    renderWithClient(
      <DataGrid
        definition={definition}
        data={{ ...data, items: [{ ...data.items[0], children: [{ Id: 4, Summary: 'Child' }] }] }}
      />,
    )

    expect(screen.getByText('Warm')).toBeInTheDocument()
    expect(screen.queryByText('Child')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /^Expand row/ })).not.toBeInTheDocument()
  })

  it('renders grouped summary rows as read-only when grouping is active', async () => {
    const groupedData: GridDataResponse = {
      items: [
        { Summary: 'Cool', __count: 2, Date: '2026-12-20', TemperatureC: 15 },
        { Summary: 'Warm', __count: 1, Date: '2026-12-21', TemperatureC: 30 },
      ],
      page: 1,
      pageSize: 20,
      totalCount: 2,
      totalPages: 1,
      hasNextPage: false,
      hasPreviousPage: false,
    }

    renderWithClient(
      <DataGrid
        definition={definition}
        data={groupedData}
        initialQuery={{ groupBy: ['Summary'] }}
      >
        <Probe />
        <DataGridToolbar showExport={false} showViews={false} />
        <DataGridTable
          rowActions={() => <button type="button">Edit row</button>}
        />
      </DataGrid>,
    )

    expect(screen.getByLabelText('Group by')).toHaveValue('Summary')
    const groupRows = document.querySelectorAll('tr[data-group-row="true"]')
    expect(groupRows).toHaveLength(2)
    expect(groupRows[0]).toHaveTextContent('Cool')
    expect(groupRows[0]).toHaveTextContent('(2)')
    expect(groupRows[1]).toHaveTextContent('(1)')
    expect(screen.queryByLabelText('Select all rows on page')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Edit row' })).not.toBeInTheDocument()
  })

  it('renders hierarchical group rows and collapses and expands child groups', async () => {
    const user = userEvent.setup()
    const hierarchicalData: GridDataResponse = {
      items: [
        { Summary: 'Cool', __count: 3, __level: 0, TemperatureC: 20 },
        { Summary: 'Cool', Date: '2026-12-20', __count: 2, __level: '1', TemperatureC: 15 },
        { Summary: 'Cool', Date: '2026-12-21', __count: 1, __level: '1', TemperatureC: 30 },
        { Summary: 'Warm', __count: 1, __level: 0, TemperatureC: 40 },
        { Summary: 'Warm', Date: '2026-12-22', __count: 1, __level: '1', TemperatureC: 40 },
      ],
      page: 1,
      pageSize: 20,
      totalCount: 2,
      totalPages: 1,
      hasNextPage: false,
      hasPreviousPage: false,
    }

    renderWithClient(
      <DataGrid
        definition={definition}
        data={hierarchicalData}
        initialQuery={{ groupBy: ['Summary', 'Date'] }}
      >
        <Probe />
        <DataGridToolbar showExport={false} showViews={false} />
        <DataGridTable />
      </DataGrid>,
    )

    expect(screen.getByLabelText('Group by')).toHaveValue('Summary')
    expect(screen.getByLabelText('Group by level 2')).toHaveValue('Date')
    expect(document.querySelectorAll('tr[data-group-row="true"]')).toHaveLength(5)
    expect(screen.getAllByText('Cool')).toHaveLength(3)

    await user.click(screen.getByRole('button', { name: 'Collapse group Cool' }))
    expect(document.querySelectorAll('tr[data-group-row="true"]')).toHaveLength(3)
    expect(screen.getAllByText('Cool')).toHaveLength(1)

    await user.click(screen.getByRole('button', { name: 'Expand group Cool' }))
    expect(document.querySelectorAll('tr[data-group-row="true"]')).toHaveLength(5)
    expect(screen.getAllByText('Cool')).toHaveLength(3)
  })

  it('expands a leaf group to detail rows filtered by the group value', async () => {
    const user = userEvent.setup()
    const groupedData: GridDataResponse = {
      items: [
        { Summary: 'Cool', __count: 2, TemperatureC: 15 },
        { Summary: 'Warm', __count: 1, TemperatureC: 30 },
      ],
      page: 1,
      pageSize: 20,
      totalCount: 2,
      totalPages: 1,
      hasNextPage: false,
      hasPreviousPage: false,
    }
    const getData = vi.fn().mockResolvedValue({
      items: [
        { Id: 7, Summary: 'Cool', Date: '2026-12-20' },
        { Id: 8, Summary: 'Cool', Date: '2026-12-21' },
      ],
      page: 1,
      pageSize: 100,
      totalCount: 2,
      totalPages: 1,
      hasNextPage: false,
      hasPreviousPage: false,
    })
    const adapter = { getData } as unknown as DataTableRestAdapter

    renderWithClient(
      <DataGrid
        tableKey="WeatherForecasts"
        definition={definition}
        data={groupedData}
        adapter={adapter}
        initialQuery={{ groupBy: ['Summary'] }}
      >
        <DataGridTable />
      </DataGrid>,
    )

    await user.click(screen.getByRole('button', { name: 'Expand group Cool' }))

    await waitFor(() =>
      expect(document.querySelectorAll('tr[data-detail-row="true"]')).toHaveLength(2),
    )
    expect(getData).toHaveBeenCalledTimes(1)
    const [, request] = getData.mock.calls[0] as [string, GridQueryRequest]
    expect(request.groupBy).toBeNull()
    expect(request.filters).toEqual([])
    expect(request.groupPath).toEqual([{ id: 'Summary', value: 'Cool' }])

    await user.click(screen.getByRole('button', { name: 'Collapse group Cool' }))
    expect(document.querySelectorAll('tr[data-detail-row="true"]')).toHaveLength(0)
  })

  it('filters multi-level leaf detail rows by every group level', async () => {
    const user = userEvent.setup()
    const hierarchicalData: GridDataResponse = {
      items: [
        { Summary: 'Cool', __count: 2, __level: 0, TemperatureC: 20 },
        { Summary: 'Cool', Date: '2026-12-20', __count: 2, __level: 1, TemperatureC: 15 },
      ],
      page: 1,
      pageSize: 20,
      totalCount: 1,
      totalPages: 1,
      hasNextPage: false,
      hasPreviousPage: false,
    }
    const getData = vi.fn().mockResolvedValue({
      items: [{ Id: 7, Summary: 'Cool', Date: '2026-12-20' }],
      page: 1,
      pageSize: 100,
      totalCount: 1,
      totalPages: 1,
      hasNextPage: false,
      hasPreviousPage: false,
    })
    const adapter = { getData } as unknown as DataTableRestAdapter

    renderWithClient(
      <DataGrid
        tableKey="WeatherForecasts"
        definition={definition}
        data={hierarchicalData}
        adapter={adapter}
        initialQuery={{ groupBy: ['Summary', 'Date'] }}
      >
        <DataGridTable />
      </DataGrid>,
    )

    await user.click(screen.getByRole('button', { name: 'Expand group 2026-12-20' }))

    await waitFor(() =>
      expect(document.querySelectorAll('tr[data-detail-row="true"]')).toHaveLength(1),
    )
    const [, request] = getData.mock.calls[0] as [string, GridQueryRequest]
    expect(request.groupBy).toBeNull()
    expect(request.filters).toEqual([])
    expect(request.groupPath).toEqual([
      { id: 'Summary', value: 'Cool' },
      { id: 'Date', value: '2026-12-20' },
    ])
  })

  it('keeps ordinary page data and aggregated group detail pages in separate cache entries', async () => {
    const user = userEvent.setup()
    const detailItems = Array.from({ length: 205 }, (_, i) => ({ Id: i + 1, Summary: 'Warm' }))
    const grouped = { ...data, pageSize: 100, items: [{ Summary: 'Warm', __count: 205 }] }
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    const getData = vi.fn(async (_key: string, request: GridQueryRequest) =>
      request.groupBy?.length
        ? grouped
        : {
          ...data, page: request.page, pageSize: request.pageSize, totalCount: 205, totalPages: 3,
          items: detailItems.slice((request.page - 1) * 100, request.page * 100),
          hasNextPage: request.page < 3, hasPreviousPage: request.page > 1,
        })
    const adapter = { getData } as unknown as DataTableRestAdapter
    const ordinary: GridQueryRequest = {
      page: 1, pageSize: 100, search: null, sorting: [], filters: [],
      groupBy: null, groupPath: [{ id: 'Summary', value: 'Warm' }],
    }
    const firstPage = await getData('WeatherForecasts', ordinary)
    queryClient.setQueryData(gridQueryKeys.data('WeatherForecasts', ordinary), firstPage)
    getData.mockClear()
    render(
      <QueryClientProvider client={queryClient}>
        <DataGrid definition={definition} data={grouped} tableKey="WeatherForecasts"
          adapter={adapter} initialQuery={{ groupBy: ['Summary'], pageSize: 100 }} persistence={false}>
          <DataGridTable virtualizeThreshold={1000} />
        </DataGrid>
      </QueryClientProvider>,
    )
    await user.click(screen.getByRole('button', { name: 'Expand group Warm' }))
    await waitFor(() => expect(document.querySelectorAll('tr[data-detail-row="true"]')).toHaveLength(205))
    expect(getData.mock.calls.map(([, request]) => request.page)).toEqual([1, 2, 3])
    expect(queryClient.getQueryData(gridQueryKeys.data('WeatherForecasts', ordinary))).toEqual(firstPage)
    expect(queryClient.getQueryData(gridQueryKeys.groupDetails('WeatherForecasts', ordinary))).toMatchObject({
      items: detailItems, totalCount: 205,
    })
    await queryClient.invalidateQueries({ queryKey: ['grids', 'WeatherForecasts', 'data'], refetchType: 'none' })
    expect(queryClient.getQueryState(gridQueryKeys.groupDetails('WeatherForecasts', ordinary))?.isInvalidated).toBe(true)
  })

  it('partitions actual group expansion, ungrouping and page navigation', async () => {
    const user = userEvent.setup()
    const rows = Array.from({ length: 205 }, (_, i) => ({ Id: i + 1, Summary: 'Warm' }))
    const getData = vi.fn(async (_key: string, request: GridQueryRequest): Promise<GridDataResponse> => {
      if (request.groupBy?.length) {
        return { ...data, pageSize: 100, items: [{ Summary: 'Warm', __count: 205 }], totalCount: 1 }
      }
      return {
        ...data, page: request.page, pageSize: request.pageSize,
        items: rows.slice((request.page - 1) * 100, request.page * 100),
        totalCount: 205, totalPages: 3, hasNextPage: request.page < 3,
        hasPreviousPage: request.page > 1,
      }
    })
    renderWithClient(
      <DataGrid definition={definition} tableKey="WeatherForecasts" persistence={false}
        adapter={{ getData } as unknown as DataTableRestAdapter}
        initialQuery={{ pageSize: 100, filters: [{ id: 'Summary', operator: 'equals', value: 'Warm' }] }}>
        <DataGridToolbar showViews={false} showExport={false} />
        <DataGridTable virtualizeThreshold={1000} />
        <DataGridPagination />
      </DataGrid>,
    )
    await waitFor(() => expect(screen.getAllByRole('checkbox', { name: /^Select row / })).toHaveLength(100))
    await user.click(screen.getByLabelText('Select row 1'))
    expect(screen.getByLabelText('Select row 1')).toBeChecked()
    await user.selectOptions(screen.getByLabelText('Group by'), 'Summary')
    await user.click(await screen.findByRole('button', { name: 'Expand group Warm' }))
    await waitFor(() => expect(document.querySelectorAll('tr[data-detail-row="true"]')).toHaveLength(205))
    expect(screen.queryByRole('checkbox', { name: /^Select row / })).not.toBeInTheDocument()
    await user.selectOptions(screen.getByLabelText('Group by'), '')
    await waitFor(() => expect(screen.getAllByRole('checkbox', { name: /^Select row / })).toHaveLength(100))
    expect(screen.getByText('Page 1 of 3')).toBeVisible()
    expect(screen.queryByText('undefined rows')).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Next page' }))
    await waitFor(() => expect(screen.getByLabelText('Select row 101')).toBeVisible())
    expect(screen.queryByLabelText('Select row 1')).not.toBeInTheDocument()
    expect(screen.getAllByRole('checkbox', { name: /^Select row / })).toHaveLength(100)
    expect(getData.mock.calls.filter(([, request]) => request.groupPath).map(([, request]) => request.page)).toEqual([1, 2, 3])
  })

  it('never remaps placeholder group rows to a different ordered grouping schema', async () => {
    const user = userEvent.setup()
    const ids = [
      { Summary: 'Warm', __count: 2, __level: 0 },
      { Summary: 'Warm', Id: 41, __count: 1, __level: 1 },
      { Summary: 'Warm', Id: 42, __count: 1, __level: 1 },
    ]
    const dates = [
      { Summary: 'Warm', __count: 2, __level: 0 },
      { Summary: 'Warm', Date: '2026-12-20', __count: 1, __level: 1 },
      { Summary: 'Warm', Date: '2026-12-21', __count: 1, __level: 1 },
    ]
    let finish!: (value: GridDataResponse) => void
    const delayed = new Promise<GridDataResponse>((resolve) => { finish = resolve })
    const getData = vi.fn(async (_key: string, request: GridQueryRequest): Promise<GridDataResponse> => {
      if (request.groupBy?.includes('Date')) return delayed
      return { ...data, items: ids, totalCount: ids.length }
    })
    renderWithClient(
      <DataGrid definition={definition} tableKey="WeatherForecasts" persistence={false}
        adapter={{ getData } as unknown as DataTableRestAdapter} initialQuery={{ groupBy: ['Summary', 'Id'] }}>
        <DataGridToolbar showViews={false} showExport={false} />
        <DataGridTable />
      </DataGrid>,
    )
    await screen.findByRole('button', { name: 'Expand group 42' })
    expect(document.querySelectorAll('tr[data-group-row="true"]')).toHaveLength(3)
    await user.selectOptions(screen.getByLabelText('Group by level 2'), 'Date')

    // While the new response is pending, the old Id groups must not be assigned
    // Date keys. Otherwise both children become group:["Warm",null], corrupting
    // the React/TanStack row identity and leaving duplicate/orphan rows.
    expect(document.querySelectorAll('tr[data-group-row="true"]')).toHaveLength(0)
    finish({ ...data, items: dates, totalCount: dates.length })
    await waitFor(() => expect(document.querySelectorAll('tr[data-group-row="true"]')).toHaveLength(3))
    expect(screen.getByRole('button', { name: 'Expand group 2026-12-20' })).toBeVisible()
    expect(screen.getByRole('button', { name: 'Expand group 2026-12-21' })).toBeVisible()
  })

  it('keeps stable group identities even when a group Id equals another group index', async () => {
    const user = userEvent.setup()
    renderWithClient(
      <DataGrid definition={definition} initialQuery={{ groupBy: ['Summary', 'Id'] }}
        data={{ ...data, items: [
          { Summary: 'A', __level: 0, __count: 2 },
          { Summary: 'A', Id: 2, __level: 1, __count: 1 },
          { Summary: 'A', Id: 3, __level: 1, __count: 1 },
          { Summary: 'B', __level: 0, __count: 1 },
          { Summary: 'B', Id: 4, __level: 1, __count: 1 },
        ] }}>
        <DataGridTable />
      </DataGrid>,
    )
    expect(screen.getByRole('button', { name: 'Collapse group B' })).toBeVisible()
    await user.click(screen.getByRole('button', { name: 'Collapse group A' }))
    expect(screen.getByRole('button', { name: 'Collapse group B' })).toBeVisible()
    expect(screen.getByRole('button', { name: 'Expand group 4' })).toBeVisible()
    expect(document.querySelectorAll('tr[data-group-row="true"]')).toHaveLength(3)
  })

  it('drills into non-filterable columns and distinguishes null and empty keys with twenty original filters', async () => {
    const user = userEvent.setup()
    const filters = Array.from({ length: 20 }, () => ({ id: 'Date', operator: 'equals', value: '2026-12-20' }))
    const getData = vi.fn()
      .mockRejectedValueOnce(new Error('Server error'))
      .mockResolvedValue({ ...data, items: [], totalCount: 0 })
    renderWithClient(
      <DataGrid definition={{ ...definition, columns: definition.columns.map(column =>
          column.key === 'Summary' ? { ...column, filterable: false, allowedOperators: [] } : column) }}
        adapter={{ getData } as unknown as DataTableRestAdapter} tableKey="WeatherForecasts"
        initialQuery={{ groupBy: ['Summary'], filters }} persistence={false}
        data={{ ...data, items: [
          { Summary: null, __count: 1 },
          { Summary: '', __count: 1 },
        ] }}>
        <DataGridTable />
      </DataGrid>,
    )
    await user.click(screen.getByRole('button', { name: 'Expand group (null)' }))
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Failed to load group rows'))
    await user.click(screen.getByRole('button', { name: 'Expand group (empty)' }))
    expect(await screen.findByText('No rows in this group.')).toBeVisible()
    expect(getData.mock.calls[0][1].groupPath).toEqual([{ id: 'Summary', value: null }])
    expect(getData.mock.calls[1][1].groupPath).toEqual([{ id: 'Summary', value: '' }])
    expect(getData.mock.calls[0][1].filters).toEqual(filters)
  })

  it('renders a hidden non-filterable group key and permits its exact drill-down', async () => {
    const user = userEvent.setup()
    const hiddenDefinition = {
      ...definition,
      columns: [...definition.columns, {
        ...definition.columns[1], key: 'CreatedBy', title: 'Created by',
        defaultVisible: false, filterable: false, allowedOperators: [],
      }],
    }
    const getData = vi.fn().mockResolvedValue({ ...data, items: [{ Id: 1, CreatedBy: 'system' }], totalCount: 1 })
    renderWithClient(
      <DataGrid definition={hiddenDefinition} tableKey="WeatherForecasts" persistence={false}
        adapter={{ getData } as unknown as DataTableRestAdapter}
        initialQuery={{ groupBy: ['CreatedBy'] }}
        data={{ ...data, items: [{ CreatedBy: 'system', __count: 1 }] }}>
        <DataGridTable />
      </DataGrid>,
    )
    expect(screen.queryByRole('columnheader', { name: /Created by/ })).not.toBeInTheDocument()
    expect(screen.getByText('Created by:')).toBeVisible()
    await user.click(screen.getByRole('button', { name: 'Expand group system' }))
    await waitFor(() => expect(document.querySelectorAll('tr[data-detail-row="true"]')).toHaveLength(1))
    expect(getData.mock.calls[0][1].groupPath).toEqual([{ id: 'CreatedBy', value: 'system' }])
  })

  it('shows an explicit message when a locally provided group has no table key', async () => {
    const user = userEvent.setup()
    renderWithClient(
      <DataGrid definition={definition} initialQuery={{ groupBy: ['Summary'] }}
        data={{ ...data, items: [{ Summary: 'Warm', __count: 2 }] }} persistence={false}>
        <DataGridTable />
      </DataGrid>,
    )
    await user.click(screen.getByRole('button', { name: 'Expand group Warm' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Group details require a table key.')
  })

  it('renders the exact Celsius values in WeatherForecast detail cells with the real weather renderer', async () => {
    const user = userEvent.setup()
    const weatherDefinition = {
      ...definition,
      columns: [...definition.columns, {
        ...definition.columns[0], key: 'TemperatureC', title: 'Temperatura (°C)',
        alwaysVisible: false, renderer: 'number', order: 4,
      }],
    }
    const groupSummary = 'Leaf details 2123'
    const getData = vi.fn().mockResolvedValue({
      ...data,
      items: [
        { Id: 23, Summary: groupSummary, Date: '2026-12-23', TemperatureC: 21 },
        { Id: 21, Summary: groupSummary, Date: '2026-12-21', TemperatureC: 23 },
      ],
      totalCount: 2,
    })
    renderWithClient(
      <DataGrid definition={weatherDefinition} tableKey="WeatherForecasts" persistence={false}
        renderers={weatherRendererRegistry} adapter={{ getData } as unknown as DataTableRestAdapter}
        initialQuery={{ groupBy: ['Summary'] }}
        data={{ ...data, items: [{ Summary: groupSummary, __count: 2 }] }}>
        <DataGridTable />
      </DataGrid>,
    )
    await user.click(screen.getByRole('button', { name: `Expand group ${groupSummary}` }))
    await waitFor(() => {
      const cells = [...document.querySelectorAll<HTMLElement>(
        'tr[data-detail-row="true"] td[data-column-key="TemperatureC"]',
      )]
      expect(cells).toHaveLength(2)
      expect(cells.filter(cell => within(cell).queryByText('21°C', { exact: true }))).toHaveLength(1)
      expect(cells.filter(cell => within(cell).queryByText('23°C', { exact: true }))).toHaveLength(1)
    })
  })

  it('bounds the DOM by default for a 10,000-row grouped response', () => {
    const items = Array.from({ length: 10_000 }, (_, i) => ({ Id: i + 1, Summary: `G${i}`, __count: 1 }))
    renderWithClient(
      <DataGrid definition={definition} initialQuery={{ groupBy: ['Id'] }}
        data={{ ...data, items, totalCount: items.length }} persistence={false}>
        <DataGridTable />
      </DataGrid>,
    )
    const rendered = document.querySelectorAll('tr[data-group-row="true"]').length
    expect(rendered).toBeGreaterThan(0)
    expect(rendered).toBeLessThan(30)
  })

  it('shares views and renders views from other owners as read-only', async () => {
    const user = userEvent.setup()
    const ownedView: GridView = {
      id: 1,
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
    const sharedView: GridView = {
      ...ownedView,
      id: 2,
      name: 'Team',
      isShared: true,
      isOwner: false,
    }
    const ownedSharedView: GridView = {
      ...ownedView,
      id: 3,
      name: 'OwnedShared',
      isShared: true,
    }
    const adapter = {
      listViews: vi.fn().mockResolvedValue([ownedView, ownedSharedView, sharedView]),
      createView: vi
        .fn()
        .mockResolvedValue({ ...ownedView, id: 4, name: 'Shared view', isShared: true }),
      updateView: vi.fn().mockResolvedValue({ ...ownedView, isShared: true }),
      deleteView: vi.fn().mockResolvedValue(undefined),
      setDefaultView: vi.fn().mockResolvedValue({ ...ownedView, isDefault: true }),
    } as unknown as DataTableRestAdapter

    renderWithClient(
      <DataGrid
        tableKey="WeatherForecasts"
        definition={definition}
        data={data}
        adapter={adapter}
      >
        <Probe />
        <DataGridToolbar showExport={false} />
      </DataGrid>,
    )

    await user.click(screen.getByRole('button', { name: 'Views' }))
    await waitFor(() =>
      expect(screen.getByRole('button', { name: 'Apply view Team' })).toBeInTheDocument(),
    )

    expect(screen.getByText('Shared · read-only')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Rename view Team' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Delete view Team' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Set Team as default' })).not.toBeInTheDocument()
    expect(screen.queryByLabelText('Share view Team')).not.toBeInTheDocument()

    const shareToggle = screen.getByLabelText('Share view Warm')
    expect(shareToggle).not.toBeChecked()
    await user.click(shareToggle)
    await waitFor(() =>
      expect(adapter.updateView).toHaveBeenCalledWith(
        'WeatherForecasts',
        1,
        expect.objectContaining({ name: 'Warm', isShared: true }),
      ),
    )

    await user.click(screen.getByRole('button', { name: 'Rename view OwnedShared' }))
    const renameInput = screen.getByLabelText('Rename view OwnedShared')
    await user.clear(renameInput)
    await user.type(renameInput, 'OwnedShared 2')
    await user.click(screen.getByRole('button', { name: 'Save name' }))
    await waitFor(() =>
      expect(adapter.updateView).toHaveBeenCalledWith(
        'WeatherForecasts',
        3,
        expect.objectContaining({ name: 'OwnedShared 2', isShared: true }),
      ),
    )

    await user.type(screen.getByLabelText('New view name'), 'Shared view')
    await user.click(screen.getByLabelText('Share view'))
    await user.click(screen.getByRole('button', { name: 'Save view' }))
    await waitFor(() => expect(adapter.createView).toHaveBeenCalled())
    const [, createRequest] = (adapter.createView as ReturnType<typeof vi.fn>).mock.calls[0]
    expect(createRequest).toMatchObject({ name: 'Shared view', isShared: true })
  })

  it.each([false, true])('exports the current page or all filtered rows (nested: %s)', async (nested) => {
    const user = userEvent.setup()
    const filterGroup: GridFilterGroup = {
      operator: 'and',
      filters: [],
      groups: [{
        operator: 'or', filters: [{ id: 'Summary', operator: 'contains', value: 'wind' }], groups: [],
      }],
    }
    const adapter = {
      createExport: vi.fn().mockResolvedValue({
        requestId: 'req-1',
        message: 'Export started',
        downloadUrl: null,
        fileName: null,
      }),
      getExportStatus: vi.fn().mockResolvedValue({
        requestId: 'req-1',
        status: 'Completed',
        fileName: 'WeatherForecasts.csv',
        downloadUrl: '/api/datatable/exports/req-1/download',
        error: null,
      }),
      downloadExport: vi.fn().mockResolvedValue(new Blob(['ID\n1\n'], { type: 'text/csv' })),
    } as unknown as DataTableRestAdapter

    renderWithClient(
      <DataGrid
        tableKey="WeatherForecasts"
        definition={definition}
        data={data}
        adapter={adapter}
        initialQuery={nested ? { filterGroup } : undefined}
      >
        <Probe />
        <DataGridToolbar showViews={false} />
      </DataGrid>,
    )

    await user.click(screen.getByRole('button', { name: 'Export' }))
    await user.click(screen.getByRole('menuitem', { name: 'Export current page' }))

    await waitFor(() => expect(adapter.createExport).toHaveBeenCalled())
    const [, firstRequest] = (adapter.createExport as ReturnType<typeof vi.fn>).mock.calls[0]
    expect(firstRequest).toMatchObject({
      page: 1,
      pageSize: 20,
      search: null,
      sorting: [],
      filters: [],
      allFiltered: false,
    })
    await waitFor(() =>
      expect(screen.getByRole('status')).toHaveTextContent(
        'Export ready: WeatherForecasts.csv',
      ),
    )

    const createObjectUrl = vi.fn(() => 'blob:preview')
    const revokeObjectUrl = vi.fn()
    Object.defineProperty(URL, 'createObjectURL', { configurable: true, value: createObjectUrl })
    Object.defineProperty(URL, 'revokeObjectURL', { configurable: true, value: revokeObjectUrl })
    await user.click(screen.getByRole('button', { name: 'Download CSV' }))
    await waitFor(() =>
      expect(adapter.downloadExport).toHaveBeenCalledWith('req-1'),
    )
    expect(createObjectUrl).toHaveBeenCalled()
    expect(revokeObjectUrl).toHaveBeenCalledWith('blob:preview')

    await user.click(screen.getByRole('button', { name: 'Export' }))
    await user.click(screen.getByRole('menuitem', { name: 'Export all filtered' }))
    await waitFor(() => expect(adapter.createExport).toHaveBeenCalledTimes(2))
    const [, secondRequest] = (adapter.createExport as ReturnType<typeof vi.fn>).mock.calls[1]
    expect(secondRequest).toMatchObject({ allFiltered: true })
    if (nested) {
      expect(firstRequest.filterGroup).toEqual(filterGroup)
      expect(secondRequest.filterGroup).toEqual(filterGroup)
    } else {
      expect(firstRequest).not.toHaveProperty('filterGroup')
      expect(secondRequest).not.toHaveProperty('filterGroup')
    }
  })

  it('virtualizes rows only when the threshold is reached', () => {
    const manyRows = Array.from({ length: 50 }, (_, index) => ({
      Id: index + 1,
      Summary: `Row ${index + 1}`,
      Date: '2026-12-20',
    }))
    const largeData: GridDataResponse = {
      ...data,
      items: manyRows,
      totalCount: manyRows.length,
    }

    const { unmount } = renderWithClient(
      <DataGrid definition={definition} data={largeData} virtualizeThreshold={10} />,
    )
    const virtualizedRows = screen.getAllByLabelText(/^Select row /)
    expect(virtualizedRows.length).toBeGreaterThan(0)
    expect(virtualizedRows.length).toBeLessThan(50)
    unmount()

    renderWithClient(
      <DataGrid definition={definition} data={largeData} virtualizeThreshold={100} />,
    )
    expect(screen.getAllByLabelText(/^Select row /)).toHaveLength(50)
  })
})
