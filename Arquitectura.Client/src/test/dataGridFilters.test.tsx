import type { ReactNode } from 'react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import {
  DataGrid,
  DataGridFilters,
  buildFilterValue,
  formatFilterValue,
  isValuelessOperator,
  parseFilterScalar,
  useDataGridContext,
} from '@/components/data-grid'
import type { GridDataResponse, GridDefinition } from '@/components/data-grid/types'

const filterDefinition: GridDefinition = {
  tableKey: 'FilterGrid',
  title: 'Filter grid',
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
      key: 'Name',
      title: 'Name',
      description: null,
      dataType: 'string',
      renderer: 'text',
      format: null,
      defaultVisible: true,
      order: 0,
      width: 140,
      minWidth: null,
      maxWidth: null,
      alignment: null,
      sortable: true,
      filterable: true,
      searchable: true,
      resizable: true,
      reorderable: true,
      pinnable: true,
      alwaysVisible: false,
      filterType: null,
      allowedOperators: ['contains', 'equals'],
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
      order: 1,
      width: 160,
      minWidth: null,
      maxWidth: null,
      alignment: null,
      sortable: true,
      filterable: true,
      searchable: true,
      resizable: true,
      reorderable: true,
      pinnable: true,
      alwaysVisible: false,
      filterType: null,
      allowedOperators: ['contains', 'equals', 'isEmpty'],
      defaultValue: null,
      metadata: {
        options: [
          { value: 'Warm', label: 'Warm day' },
          { value: 'Cold', label: 'Cold day' },
        ],
      },
    },
    {
      key: 'Id',
      title: 'ID',
      description: null,
      dataType: 'integer',
      renderer: 'number',
      format: null,
      defaultVisible: true,
      order: 2,
      width: 80,
      minWidth: null,
      maxWidth: null,
      alignment: 'right',
      sortable: true,
      filterable: true,
      searchable: false,
      resizable: true,
      reorderable: true,
      pinnable: true,
      alwaysVisible: false,
      filterType: null,
      allowedOperators: ['equals', 'between', 'in'],
      defaultValue: null,
      metadata: null,
    },
    {
      key: 'Active',
      title: 'Active',
      description: null,
      dataType: 'boolean',
      renderer: 'boolean',
      format: null,
      defaultVisible: true,
      order: 3,
      width: 100,
      minWidth: null,
      maxWidth: null,
      alignment: null,
      sortable: true,
      filterable: true,
      searchable: false,
      resizable: true,
      reorderable: true,
      pinnable: true,
      alwaysVisible: false,
      filterType: null,
      allowedOperators: ['isTrue', 'equals'],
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
      order: 4,
      width: 140,
      minWidth: null,
      maxWidth: null,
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
    {
      key: 'Fixed',
      title: 'Fixed',
      description: null,
      dataType: 'string',
      renderer: 'text',
      format: null,
      defaultVisible: true,
      order: 5,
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

const filterData: GridDataResponse = {
  items: [{ Name: 'Warm', Id: 1, Summary: 'Warm', Active: true, Date: '2026-12-20', Fixed: 'x' }],
  page: 1,
  pageSize: 20,
  totalCount: 1,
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

function FilterProbe() {
  const grid = useDataGridContext()
  return (
    <>
      <div data-testid="filters">{JSON.stringify(grid.query.filters)}</div>
      <div data-testid="filter-request">{JSON.stringify(grid.queryRequest)}</div>
    </>
  )
}

async function openEditor(user: ReturnType<typeof userEvent.setup>) {
  await user.click(screen.getByRole('button', { name: 'Añadir filtro' }))
  expect(screen.getByLabelText('Columna del filtro')).toBeInTheDocument()
}

describe('grid filter values', () => {
  const summary = filterDefinition.columns[1]
  const id = filterDefinition.columns[2]
  const active = filterDefinition.columns[3]
  const date = filterDefinition.columns[4]

  it('parses and validates scalar and structured filter values', () => {
    expect(isValuelessOperator('isEmpty')).toBe(true)
    expect(isValuelessOperator('contains')).toBe(false)
    expect(parseFilterScalar(id, '5')).toBe(5)
    expect(parseFilterScalar(id, '')).toBeUndefined()
    expect(parseFilterScalar(active, 'true')).toBe(true)
    expect(parseFilterScalar(active, 'maybe')).toBeUndefined()
    expect(parseFilterScalar(date, '2026-12-20')).toBe('2026-12-20')

    expect(buildFilterValue(summary, 'isEmpty', undefined)).toEqual({ valid: true })
    expect(buildFilterValue(id, 'equals', '5')).toEqual({ valid: true, value: 5 })
    expect(buildFilterValue(id, 'equals', 'abc')).toEqual({ valid: false })
    expect(buildFilterValue(id, 'between', ['1', '10'])).toEqual({
      valid: true,
      value: [1, 10],
    })
    expect(buildFilterValue(id, 'between', ['1', ''])).toEqual({ valid: false })
    expect(buildFilterValue(id, 'in', '1, 2, 3')).toEqual({
      valid: true,
      value: [1, 2, 3],
    })
    expect(buildFilterValue(id, 'in', ' , ')).toEqual({ valid: false })
    expect(buildFilterValue(active, 'equals', 'true')).toEqual({ valid: true, value: true })
    expect(buildFilterValue(active, 'isTrue', undefined)).toEqual({ valid: true })
  })

  it('formats filter values for chips', () => {
    expect(formatFilterValue(summary, 'equals', 'Warm')).toBe('Warm day')
    expect(formatFilterValue(id, 'between', [1, 10])).toBe('1; 10')
    expect(formatFilterValue(active, 'equals', true)).toBe('Sí')
    expect(formatFilterValue(summary, 'isEmpty', undefined)).toBe('')
  })
})

describe('DataGridFilters', () => {
  it('applies and clears a nested AND/OR group without replacing flat filters', async () => {
    const user = userEvent.setup()
    renderWithClient(
      <DataGrid
        definition={filterDefinition}
        data={filterData}
        initialQuery={{ page: 2, filters: [{ id: 'Name', operator: 'contains', value: 'day' }] }}
      >
        <FilterProbe />
        <DataGridFilters />
      </DataGrid>,
    )

    await user.click(screen.getByRole('button', { name: 'Añadir grupo de filtros' }))
    const apply = screen.getByRole('button', { name: 'Aplicar grupo de filtros' })
    expect(apply).toBeDisabled()
    await user.selectOptions(screen.getByLabelText('Operador del grupo'), 'or')
    await user.click(screen.getByRole('button', { name: 'Añadir regla' }))
    await user.type(screen.getByLabelText('Valor del filtro'), 'Warm')
    await user.click(screen.getByRole('button', { name: 'Añadir subgrupo' }))
    expect(apply).toBeDisabled()
    const nested = screen.getByRole('group', { name: 'Subgrupo 1' })
    await user.click(within(nested).getByRole('button', { name: 'Añadir regla' }))
    await user.type(within(nested).getByLabelText('Valor del filtro'), 'Cold')
    await user.click(apply)

    const request = JSON.parse(screen.getByTestId('filter-request').textContent!)
    expect(request).toMatchObject({
      page: 1,
      filters: [{ id: 'Name', operator: 'contains', value: 'day' }],
      filterGroup: {
        operator: 'or',
        filters: [{ id: 'Name', operator: 'contains', value: 'Warm' }],
        groups: [{
          operator: 'and',
          filters: [{ id: 'Name', operator: 'contains', value: 'Cold' }],
          groups: [],
        }],
      },
    })
    await user.click(screen.getByRole('button', { name: 'Quitar grupo de filtros' }))
    expect(JSON.parse(screen.getByTestId('filter-request').textContent!)).not.toHaveProperty('filterGroup')
    expect(screen.getByText('Name: Contiene day')).toBeInTheDocument()
  })

  it('edits flat chips and nested chips by path, pruning only emptied groups', async () => {
    const user = userEvent.setup()
    renderWithClient(<DataGrid definition={filterDefinition} data={filterData}
      initialQuery={{ filters: [{ id: 'Name', operator: 'contains', value: 'old' }],
        filterGroup: { operator: 'or', filters: [{ id: 'Name', operator: 'contains', value: 'outer' }],
          groups: [{ operator: 'and', filters: [{ id: 'Name', operator: 'contains', value: 'inner' }], groups: [] }] },
      }}>
      <FilterProbe />
      <DataGridFilters />
    </DataGrid>)
    await user.click(screen.getByRole('button', { name: 'Editar filtro Name' }))
    await user.clear(screen.getByLabelText('Valor del filtro'))
    await user.type(screen.getByLabelText('Valor del filtro'), 'new')
    await user.click(screen.getByRole('button', { name: 'Aplicar', exact: true }))
    await user.click(screen.getByRole('button', { name: /Editar regla del grupo 1\.1:/ }))
    await user.clear(screen.getByLabelText('Valor del filtro'))
    await user.type(screen.getByLabelText('Valor del filtro'), 'changed')
    await user.click(screen.getByRole('button', { name: 'Aplicar regla' }))
    const getRequest = () => JSON.parse(screen.getByTestId('filter-request').textContent!)
    expect(getRequest()).toMatchObject({ filters: [{ id: 'Name', value: 'new' }], filterGroup: { operator: 'or',
      filters: [{ value: 'outer' }], groups: [{ operator: 'and', filters: [{ value: 'changed' }] }] } })
    await user.click(screen.getByRole('button', { name: /Quitar regla del grupo 1\.1:/ }))
    expect(getRequest().filterGroup).toMatchObject({ operator: 'or', filters: [{ value: 'outer' }], groups: [] })
    await user.click(screen.getByRole('button', { name: /Quitar regla del grupo 1:/ }))
    expect(getRequest()).not.toHaveProperty('filterGroup')
    expect(getRequest().filters[0].value).toBe('new')
  })

  it('adds, displays and removes a text filter', async () => {
    const user = userEvent.setup()
    renderWithClient(
      <DataGrid definition={filterDefinition} data={filterData}>
        <FilterProbe />
        <DataGridFilters />
      </DataGrid>,
    )

    await openEditor(user)
    await user.type(screen.getByLabelText('Valor del filtro'), 'Warm')
    await user.click(screen.getByRole('button', { name: 'Aplicar' }))

    expect(screen.getByText('Name: Contiene Warm')).toBeInTheDocument()
    expect(screen.getByTestId('filters')).toHaveTextContent(
      '[{"id":"Name","operator":"contains","value":"Warm"}]',
    )

    await user.click(screen.getByRole('button', { name: 'Quitar filtro Name' }))
    expect(screen.queryByText('Name: Contiene Warm')).not.toBeInTheDocument()
    expect(screen.getByTestId('filters')).toHaveTextContent('[]')
  })

  it('supports valueless, select, boolean, date and structured inputs', async () => {
    const user = userEvent.setup()
    renderWithClient(
      <DataGrid definition={filterDefinition} data={filterData}>
        <FilterProbe />
        <DataGridFilters />
      </DataGrid>,
    )

    await openEditor(user)
    await user.selectOptions(screen.getByLabelText('Columna del filtro'), 'Summary')
    await user.selectOptions(screen.getByLabelText('Operador del filtro'), 'isEmpty')
    expect(screen.queryByLabelText('Valor del filtro')).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Aplicar' }))
    expect(screen.getByText('Summary: Está vacío')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Borrar filtros/ }))

    await openEditor(user)
    await user.selectOptions(screen.getByLabelText('Columna del filtro'), 'Summary')
    await user.selectOptions(screen.getByLabelText('Operador del filtro'), 'equals')
    await user.selectOptions(screen.getByLabelText('Valor del filtro'), 'Warm')
    await user.click(screen.getByRole('button', { name: 'Aplicar' }))
    expect(screen.getByText('Summary: Igual a Warm day')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Borrar filtros/ }))

    await openEditor(user)
    await user.selectOptions(screen.getByLabelText('Columna del filtro'), 'Active')
    expect(screen.queryByLabelText('Valor del filtro')).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Aplicar' }))
    expect(screen.getByText('Active: Es verdadero')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Borrar filtros/ }))

    await openEditor(user)
    await user.selectOptions(screen.getByLabelText('Columna del filtro'), 'Active')
    await user.selectOptions(screen.getByLabelText('Operador del filtro'), 'equals')
    await user.selectOptions(screen.getByLabelText('Valor del filtro'), 'true')
    await user.click(screen.getByRole('button', { name: 'Aplicar' }))
    expect(screen.getByText('Active: Igual a Sí')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Borrar filtros/ }))

    await openEditor(user)
    await user.selectOptions(screen.getByLabelText('Columna del filtro'), 'Date')
    await user.selectOptions(screen.getByLabelText('Operador del filtro'), 'between')
    fireEvent.change(screen.getByLabelText('Desde Date'), { target: { value: '2026-12-20' } })
    fireEvent.change(screen.getByLabelText('Hasta Date'), { target: { value: '2026-12-21' } })
    await user.click(screen.getByRole('button', { name: 'Aplicar' }))
    expect(screen.getByText('Date: Entre 20 dic 2026; 21 dic 2026')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Borrar filtros/ }))

    await openEditor(user)
    await user.selectOptions(screen.getByLabelText('Columna del filtro'), 'Id')
    await user.selectOptions(screen.getByLabelText('Operador del filtro'), 'in')
    await user.type(screen.getByLabelText('Valor del filtro'), '1, 2')
    await user.click(screen.getByRole('button', { name: 'Aplicar' }))
    expect(screen.getByText('ID: En la lista 1; 2')).toBeInTheDocument()
    expect(screen.getByTestId('filters')).toHaveTextContent(
      '[{"id":"Id","operator":"in","value":[1,2]}]',
    )
  })

  it('cancels the editor without adding a filter', async () => {
    const user = userEvent.setup()
    renderWithClient(
      <DataGrid definition={filterDefinition} data={filterData}>
        <FilterProbe />
        <DataGridFilters />
      </DataGrid>,
    )

    await openEditor(user)
    await user.click(screen.getByRole('button', { name: 'Cancelar' }))
    expect(screen.queryByLabelText('Columna del filtro')).not.toBeInTheDocument()
    expect(screen.getByTestId('filters')).toHaveTextContent('[]')
  })
})
