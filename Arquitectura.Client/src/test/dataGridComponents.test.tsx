import { LanguageSelect } from '@/components/LanguageSelect'
import { setUiLocale } from '@/lib/uiText'
import { localizeGridDefinition } from '@/components/data-grid/utils/localizeDefinition'
import type { ReactNode } from 'react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import {
  DataGrid,
  DataGridEmptyState,
  DataGridErrorState,
  DataGridLoadingState,
  DataGridPagination,
  DataGridSelectionBar,
  DataGridTable,
  DataGridToolbar,
  useDataGridContext,
} from '@/components/data-grid'
import type { DataTableRestAdapter } from '@/components/data-grid/adapters/rest/dataTableRestAdapter'
import type { GridDataResponse, GridDefinition } from '@/components/data-grid/types'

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
      allowedOperators: ['equals', 'between', 'in'],
      defaultValue: null,
      metadata: null,
    },
    {
      key: 'Summary',
      title: 'Summary',
      description: null,
      dataType: 'status',
      renderer: 'status',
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
      allowedOperators: ['contains', 'equals', 'isEmpty', 'isTrue'],
      defaultValue: null,
      metadata: {
        options: [
          { value: 'Warm', label: 'Warm day' },
          { value: 'Cold', label: 'Cold day' },
        ],
        variants: { Warm: 'success', Cold: 'secondary' },
      },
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
      allowedOperators: ['equals', 'before', 'between'],
      defaultValue: null,
      metadata: null,
    },
    {
      key: 'Fixed',
      title: 'Fixed',
      description: null,
      dataType: 'string',
      renderer: 'text',
      format: null,
      defaultVisible: true,
      order: 4,
      width: 100,
      minWidth: null,
      maxWidth: null,
      alignment: null,
      sortable: false,
      filterable: false,
      searchable: false,
      resizable: true,
      reorderable: true,
      pinnable: true,
      alwaysVisible: false,
      filterType: null,
      allowedOperators: [],
      defaultValue: null,
      metadata: null,
    },
  ],
}

const data: GridDataResponse = {
  items: [
    { Id: 1, Summary: 'Warm', Date: '2026-12-20T00:00:00Z', Fixed: 'a' },
    { Id: 2, Summary: 'Cold', Date: '2026-12-21T00:00:00Z', Fixed: 'b' },
  ],
  page: 1,
  pageSize: 20,
  totalCount: 41,
  totalPages: 3,
  hasNextPage: true,
  hasPreviousPage: false,
}

function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: { retry: false },
      mutations: { retry: false },
    },
  })
}

function renderWithClient(ui: ReactNode) {
  const queryClient = createQueryClient()
  return {
    queryClient,
    ...render(<QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>),
  }
}

function QueryProbe() {
  const grid = useDataGridContext()
  return (
    <div data-testid="probe">
      {JSON.stringify({
        page: grid.query.page,
        pageSize: grid.query.pageSize,
        search: grid.query.search,
        sorting: grid.query.sorting,
        filters: grid.query.filters,
        groupBy: grid.query.groupBy,
        density: grid.visual.density,
        visibility: grid.visual.columnVisibility,
        selected: grid.selectedRowCount,
      })}
    </div>
  )
}

describe('DataGrid components', () => {
  it('renders headers, renderer cells, sorting indicators and row actions', async () => {
    const user = userEvent.setup()
    const { container } = renderWithClient(
      <DataGrid
        definition={definition}
        data={data}
        rowActions={(row) => <button type="button">Edit {String(row.Id)}</button>}
        actionsLabel="Actions"
      />,
    )

    expect(screen.getByRole('columnheader', { name: 'ID' })).toBeInTheDocument()
    expect(screen.getByRole('columnheader', { name: 'Summary' })).toBeInTheDocument()
    expect(screen.getByRole('columnheader', { name: 'Actions' })).toBeInTheDocument()
    expect(screen.getByText('Warm day')).toHaveAttribute('data-status-variant', 'success')
    expect(screen.getByText('Cold day')).toHaveAttribute('data-status-variant', 'secondary')
    expect(screen.getByRole('button', { name: 'Edit 1' })).toBeInTheDocument()
    expect(container.querySelector('td[data-column-key="Id"]')).toHaveTextContent('1')

    const summaryHeader = screen.getByRole('columnheader', { name: /Summary/ })
    expect(summaryHeader).toHaveAttribute('aria-sort', 'none')
    await user.click(screen.getByRole('button', { name: 'Ordenar por Summary' }))
    expect(screen.getByRole('columnheader', { name: /Summary/ })).toHaveAttribute(
      'aria-sort',
      'ascending',
    )
    await user.click(screen.getByRole('button', { name: 'Ordenar por Summary' }))
    expect(screen.getByRole('columnheader', { name: /Summary/ })).toHaveAttribute(
      'aria-sort',
      'descending',
    )
    await user.click(screen.getByRole('button', { name: 'Ordenar por Summary' }))
    expect(screen.getByRole('columnheader', { name: /Summary/ })).toHaveAttribute(
      'aria-sort',
      'none',
    )
  })

  it('selects page rows, updates the selection summary and clears selection', async () => {
    const user = userEvent.setup()
    renderWithClient(<DataGrid definition={definition} data={data} />)

    const selectAll = screen.getByLabelText('Seleccionar todas las filas de la página')
    await user.click(selectAll)
    expect(screen.getByLabelText('Seleccionar fila 1')).toBeChecked()
    expect(screen.getByLabelText('Seleccionar fila 2')).toBeChecked()
    expect(screen.getByText('2 seleccionadas')).toBeInTheDocument()

    await user.click(screen.getByLabelText('Seleccionar fila 1'))
    expect(screen.getByLabelText('Seleccionar fila 1')).not.toBeChecked()
    expect(screen.getByText('1 seleccionada')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Borrar selección/ }))
    expect(screen.queryByText(/seleccionadas$/)).not.toBeInTheDocument()
  })

  it('navigates cells with keyboard, selects ranges and activates the configured row', async () => {
    const user = userEvent.setup()
    const activate = vi.fn()
    const { container } = renderWithClient(<DataGrid definition={definition} data={data} onRowActivate={activate} />)
    const cells = container.querySelectorAll('td[data-column-key="Id"]')
    await user.click(cells[0])
    expect(cells[0]).toHaveFocus()
    await user.keyboard('{ArrowRight}')
    expect(container.querySelector('td[data-column-key="Summary"]')).toHaveFocus()
    await user.keyboard('{ArrowLeft} {Shift>}{ArrowDown}{/Shift}')
    expect(cells[1]).toHaveFocus()
    expect(screen.getByText('2 seleccionadas')).toBeVisible()
    await user.keyboard('{Escape}')
    expect(screen.queryByText('2 seleccionadas')).not.toBeInTheDocument()
    expect(cells[1]).toHaveFocus()
    await user.keyboard('{Enter}')
    expect(activate).toHaveBeenCalledWith(data.items[1])
  })

  it('distinguishes all matching from explicit IDs and clears selection when criteria change', async () => {
    const user = userEvent.setup()
    renderWithClient(<DataGrid definition={definition} data={data} tableKey="WeatherForecasts" showViews={false}
      showExport={false} bulkActions={(selection) => <span data-testid="selection-scope">{JSON.stringify(selection)}</span>} />)
    await user.click(screen.getByLabelText('Seleccionar fila 1'))
    expect(JSON.parse(screen.getByTestId('selection-scope').textContent!)).toEqual({ scope: 'rows', rowIds: ['1'], count: 1 })
    await user.click(screen.getByRole('button', { name: 'Seleccionar todas las 41 filas coincidentes' }))
    const selection = JSON.parse(screen.getByTestId('selection-scope').textContent!)
    expect(selection).toMatchObject({ scope: 'allMatching', rowIds: [], count: 41, query: { page: 1 } })
    expect(screen.getByLabelText('Seleccionar fila 2')).toBeChecked()
    expect(screen.getByLabelText('Seleccionar fila 2')).toBeDisabled()
    await user.type(screen.getByLabelText('Buscar'), 'warm')
    expect(screen.queryByTestId('selection-scope')).not.toBeInTheDocument()
    expect(screen.getByLabelText('Seleccionar fila 2')).not.toBeChecked()
  })

  it('selects from the labelled hit area and preserves mixed and disabled states', async () => {
    const user = userEvent.setup()
    renderWithClient(<DataGrid definition={definition} data={data} tableKey="WeatherForecasts" showViews={false} showExport={false} />)

    const row = screen.getByLabelText('Seleccionar fila 1')
    const page = screen.getByLabelText('Seleccionar todas las filas de la página')
    const target = row.closest('label')!
    expect(target).toContainElement(row)
    await user.click(target)
    expect(row).toBeChecked()
    expect(page).toBePartiallyChecked()
    await user.click(screen.getByRole('button', { name: 'Seleccionar todas las 41 filas coincidentes' }))
    expect(row).toBeDisabled()
    expect(page).toBeChecked()
    expect(page).toBeDisabled()
    await user.click(target)
    expect(row).toBeChecked()
    expect(screen.getByText('41 seleccionadas')).toBeVisible()
  })

  it('keeps focus within the toolbar after selecting all matching and clearing', async () => {
    const user = userEvent.setup()
    renderWithClient(<DataGrid definition={definition} data={data} tableKey="WeatherForecasts" showViews={false} showExport={false} />)

    await user.click(screen.getByLabelText('Seleccionar fila 1'))
    const allMatching = screen.getByRole('button', { name: 'Seleccionar todas las 41 filas coincidentes' })
    allMatching.focus()
    await user.keyboard('{Enter}')
    const clear = screen.getByRole('button', { name: /Borrar selección/ })
    expect(clear).toHaveFocus()
    expect(screen.getByRole('status')).not.toContainElement(clear)

    await user.keyboard('{Enter}')
    expect(screen.getByRole('toolbar')).toHaveFocus()
    await user.tab()
    expect(screen.getByLabelText('Buscar')).toHaveFocus()
  })

  it('resizes only for the captured pointer and stops after cancel or lost capture', () => {
    renderWithClient(<DataGrid definition={definition} data={data} />)
    const separator = screen.getByRole('separator', { name: 'Redimensionar Summary' })
    Object.defineProperty(separator, 'setPointerCapture', { value: vi.fn() })
    try {
      fireEvent.pointerDown(separator, { pointerId: 7, button: 0, clientX: 100 })
      fireEvent.pointerMove(separator, { pointerId: 8, clientX: 150 })
      expect(separator).toHaveAttribute('aria-valuenow', '160')
      fireEvent.pointerMove(separator, { pointerId: 7, clientX: 120 })
      expect(separator).toHaveAttribute('aria-valuenow', '180')
      fireEvent.pointerCancel(separator, { pointerId: 7 })
      fireEvent.pointerMove(separator, { pointerId: 7, clientX: 150 })
      expect(separator).toHaveAttribute('aria-valuenow', '180')

      fireEvent.pointerDown(separator, { pointerId: 9, button: 0, clientX: 100 })
      fireEvent.pointerMove(separator, { pointerId: 9, clientX: 110 })
      expect(separator).toHaveAttribute('aria-valuenow', '190')
      fireEvent.lostPointerCapture(separator, { pointerId: 9 })
      fireEvent.pointerMove(separator, { pointerId: 9, clientX: 150 })
      fireEvent.pointerMove(window, { pointerId: 9, clientX: 170 })
      expect(separator).toHaveAttribute('aria-valuenow', '190')
    } finally {
      fireEvent.pointerUp(window, { pointerId: 7 })
      fireEvent.pointerUp(window, { pointerId: 9 })
    }
  })

  it('does not resize a column after its active separator unmounts', () => {
    renderWithClient(<DataGrid definition={definition} data={data} />)
    const separator = screen.getByRole('separator', { name: 'Redimensionar Summary' })
    Object.defineProperty(separator, 'setPointerCapture', { value: vi.fn() })
    try {
      fireEvent.pointerDown(separator, { pointerId: 7, button: 0, clientX: 100 })
      fireEvent.click(screen.getByRole('button', { name: 'Columnas' }))
      const visibility = screen.getByLabelText('Mostrar u ocultar Summary')
      fireEvent.click(visibility)
      expect(separator).not.toBeInTheDocument()
      fireEvent.pointerMove(window, { pointerId: 7, clientX: 150 })
      fireEvent.click(visibility)
      expect(screen.getByRole('separator', { name: 'Redimensionar Summary' })).toHaveAttribute('aria-valuenow', '160')
    } finally {
      fireEvent.pointerUp(window, { pointerId: 7 })
    }
  })

  it('updates search, column visibility and density from the toolbar', async () => {
    const user = userEvent.setup()
    renderWithClient(
      <DataGrid definition={definition} data={data}>
        <QueryProbe />
        <DataGridToolbar />
        <DataGridTable />
      </DataGrid>,
    )

    const search = screen.getByLabelText('Buscar')
    await user.type(search, 'sun')
    expect(search).toHaveValue('sun')
    expect(screen.getByTestId('probe')).toHaveTextContent('"search":"sun"')
    await user.click(screen.getByRole('button', { name: 'Borrar búsqueda' }))
    expect(search).toHaveValue('')

    await user.click(screen.getByRole('button', { name: 'Columnas' }))
    expect(screen.getByRole('menu', { name: 'Columnas' })).toBeInTheDocument()
    const alwaysVisible = screen.getByLabelText('Mostrar u ocultar ID')
    expect(alwaysVisible).toBeDisabled()
    await user.click(screen.getByLabelText('Mostrar u ocultar Summary'))
    expect(screen.queryByRole('columnheader', { name: /Summary/ })).not.toBeInTheDocument()
    expect(screen.getByTestId('probe')).toHaveTextContent('"Summary":false')

    await user.selectOptions(screen.getByLabelText('Densidad'), 'compact')
    expect(screen.getByTestId('probe')).toHaveTextContent('"density":"compact"')
    expect(document.querySelector('tr[data-density="compact"]')).not.toBeNull()

    await user.selectOptions(screen.getByLabelText('Agrupar por'), 'Summary')
    expect(screen.getByTestId('probe')).toHaveTextContent('"groupBy":["Summary"]')
    await user.click(screen.getByRole('button', { name: 'Añadir nivel de agrupación' }))
    await user.selectOptions(screen.getByLabelText('Agrupar por nivel 2'), 'Date')
    expect(screen.getByTestId('probe')).toHaveTextContent('"groupBy":["Summary","Date"]')
    await user.click(screen.getByRole('button', { name: 'Subir nivel de agrupación 2' }))
    expect(screen.getByTestId('probe')).toHaveTextContent('"groupBy":["Date","Summary"]')
    await user.click(screen.getByRole('button', { name: 'Subir nivel de agrupación 2' }))
    expect(screen.getByTestId('probe')).toHaveTextContent('"groupBy":["Summary","Date"]')
    await user.click(screen.getByRole('button', { name: 'Quitar nivel de agrupación 2' }))
    expect(screen.getByTestId('probe')).toHaveTextContent('"groupBy":["Summary"]')
    await user.selectOptions(screen.getByLabelText('Agrupar por'), '')
    expect(screen.getByTestId('probe')).toHaveTextContent('"groupBy":[]')
  })

  it('uses toolbar and filters inside the default DataGrid layout', () => {
    renderWithClient(<DataGrid definition={definition} data={data} />)

    expect(screen.getByRole('toolbar', { name: 'Barra de herramientas de la tabla' })).toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Filtros' })).toBeInTheDocument()
    expect(screen.getByRole('navigation', { name: 'Paginación' })).toBeInTheDocument()
    expect(screen.getByRole('table')).toBeInTheDocument()
  })

  it('shows loading, empty and error states', async () => {
    renderWithClient(<DataGridLoadingState rows={2} columns={2} />)
    expect(screen.getByRole('status', { name: 'Cargando tabla' })).toBeInTheDocument()

    renderWithClient(<DataGridEmptyState title="Nothing here" description="No records" />)
    expect(screen.getByText('Nothing here')).toBeInTheDocument()
    expect(screen.getByText('No records')).toBeInTheDocument()

    const retry = vi.fn()
    renderWithClient(
      <DataGrid definition={definition} data={data}>
        <DataGridErrorState error={new Error('boom')} onRetry={retry} />
      </DataGrid>,
    )
    expect(screen.getByRole('alert')).toHaveTextContent('boom')
    await userEvent.setup().click(screen.getByRole('button', { name: 'Reintentar' }))
    expect(retry).toHaveBeenCalledTimes(1)
  })

  it('handles pagination controls and page size selection', async () => {
    const user = userEvent.setup()
    renderWithClient(
      <DataGrid definition={definition} data={data}>
        <QueryProbe />
        <DataGridPagination />
        <DataGridSelectionBar />
      </DataGrid>,
    )

    expect(screen.getByRole('button', { name: 'Página anterior' })).toBeDisabled()
    expect(screen.getByText('41 filas')).toBeInTheDocument()
    expect(screen.getByText('Página 1 de 3')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Página siguiente' }))
    expect(screen.getByText('Página 2 de 3')).toBeInTheDocument()
    expect(screen.getByTestId('probe')).toHaveTextContent('"page":2')

    fireEvent.change(screen.getByLabelText('Filas por página'), { target: { value: '50' } })
    expect(screen.getByTestId('probe')).toHaveTextContent('"page":1')
    expect(screen.getByTestId('probe')).toHaveTextContent('"pageSize":50')
  })

  it('shows error state from a failed declarative load and retries', async () => {
    const adapter = {
      getDefinition: vi.fn().mockRejectedValue(new Error('network down')),
      getPreferences: vi.fn().mockResolvedValue({
        schemaVersion: 1,
        revision: 0,
        updatedAt: null,
        preferences: null,
      }),
      getData: vi.fn(),
    } as unknown as DataTableRestAdapter

    renderWithClient(<DataGrid tableKey="WeatherForecasts" adapter={adapter} />)

    await waitFor(() =>
      expect(screen.getByRole('alert')).toHaveTextContent('network down'),
    )
    await userEvent.setup().click(screen.getByRole('button', { name: 'Reintentar' }))
    await waitFor(() => expect(adapter.getDefinition).toHaveBeenCalledTimes(2))
  })

  it('shows the empty state for an empty declarative result', async () => {
    const adapter = {
      getDefinition: vi.fn().mockResolvedValue(definition),
      getPreferences: vi.fn().mockResolvedValue({
        schemaVersion: 1,
        revision: 0,
        updatedAt: null,
        preferences: null,
      }),
      getData: vi.fn().mockResolvedValue({
        ...data,
        items: [],
        totalCount: 0,
        totalPages: 0,
        hasNextPage: false,
      }),
    } as unknown as DataTableRestAdapter

    renderWithClient(
      <DataGrid tableKey="WeatherForecasts" adapter={adapter} emptyTitle="No forecasts" />,
    )

    await waitFor(() => expect(screen.getByText('No forecasts')).toBeInTheDocument())
    expect(screen.getByText('Prueba a ajustar los filtros o la búsqueda.')).toBeInTheDocument()
  })

  it('renders loading state while the definition request is pending', () => {
    const adapter = {
      getDefinition: vi.fn(() => new Promise(() => undefined)),
      getPreferences: vi.fn(() => new Promise(() => undefined)),
      getData: vi.fn(),
    } as unknown as DataTableRestAdapter

    renderWithClient(<DataGrid tableKey="WeatherForecasts" adapter={adapter} />)

    expect(screen.getByRole('status', { name: 'Cargando tabla' })).toBeInTheDocument()
  })
})

it('switches visible grid chrome and repository metadata without resetting query state or editing domain values', async () => {
  const raw: GridDefinition = {
    ...definition,
    title: 'Pronósticos del tiempo',
    description: 'Pronósticos registrados',
    columns: definition.columns.map(column => column.key === 'Summary'
      ? { ...column, title: 'Resumen', metadata: { options: [{ value: 'Warm', label: 'Templado' }, { value: 'Custom', label: 'Etiqueta del usuario' }] } }
      : column.key === 'Date' ? { ...column, title: 'Fecha' } : column),
  }
  const english = localizeGridDefinition(raw, 'en-US')
  expect(english?.title).toBe('Weather forecasts')
  expect(english?.columns.find(column => column.key === 'Summary')?.metadata).toMatchObject({
    options: [{ value: 'Warm', label: 'Warm' }, { value: 'Custom', label: 'Etiqueta del usuario' }],
  })
  expect(raw.columns.find(column => column.key === 'Summary')?.title).toBe('Resumen')

  const user = userEvent.setup()
  try {
    renderWithClient(<><LanguageSelect /><DataGrid definition={raw} data={data}>
      <QueryProbe /><DataGridToolbar /><DataGridTable /><DataGridPagination />
    </DataGrid></>)
    expect(screen.getByRole('columnheader', { name: /Resumen/ })).toBeVisible()
    fireEvent.change(screen.getByLabelText('Buscar'), { target: { value: 'Warm' } })
    expect(screen.getByTestId('probe')).toHaveTextContent('"search":"Warm"')
    await user.selectOptions(screen.getByRole('combobox', { name: 'Idioma' }), 'en-US')
    expect(screen.getByRole('columnheader', { name: /Summary/ })).toBeVisible()
    expect(screen.getByLabelText('Rows per page')).toBeVisible()
    expect(screen.getByLabelText('Search', { exact: true })).toHaveValue('Warm')
    expect(screen.getByTestId('probe')).toHaveTextContent('"search":"Warm"')
    expect(screen.getByText('Warm', { exact: true })).toBeVisible()
    await user.selectOptions(screen.getByRole('combobox', { name: 'Language' }), 'es-ES')
    expect(screen.getByRole('columnheader', { name: /Resumen/ })).toBeVisible()
    expect(screen.getByLabelText('Buscar')).toHaveValue('Warm')
  } finally { setUiLocale('es-ES') }
})
