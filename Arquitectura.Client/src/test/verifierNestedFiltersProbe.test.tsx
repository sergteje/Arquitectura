import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { expect, it } from 'vitest'
import { DataGrid, DataGridFilters, useDataGridContext } from '@/components/data-grid'
import type { GridDataResponse, GridDefinition } from '@/components/data-grid/types'

const definition: GridDefinition = {
  tableKey: 'ProbeGrid',
  title: 'Probe',
  description: null,
  definitionVersion: 1,
  defaultPageSize: 20,
  maxPageSize: 100,
  defaultDensity: 'comfortable',
  capabilities: {
    globalSearch: true, columnReorder: true, columnResize: true, columnVisibility: true,
    columnPinning: true, selection: true, export: true,
  },
  columns: [{
    key: 'Name', title: 'Name', description: null, dataType: 'string', renderer: 'text', format: null,
    defaultVisible: true, order: 0, width: 140, minWidth: null, maxWidth: null, alignment: null,
    sortable: true, filterable: true, searchable: true, resizable: true, reorderable: true,
    pinnable: true, alwaysVisible: false, filterType: null, allowedOperators: ['contains', 'equals'],
    defaultValue: null, metadata: null,
  }],
}

const data: GridDataResponse = {
  items: [{ Name: 'Warm' }], page: 1, pageSize: 20, totalCount: 1, totalPages: 1,
  hasNextPage: false, hasPreviousPage: false,
}

function RequestProbe() {
  const grid = useDataGridContext()
  return <div data-testid="fresh-request">{JSON.stringify(grid.queryRequest)}</div>
}

it('builds and commits a nested group using keyboard controls only', async () => {
  const user = userEvent.setup()
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  })
  render(
    <QueryClientProvider client={queryClient}>
      <DataGrid definition={definition} data={data} initialQuery={{ filters: [{ id: 'Name', operator: 'contains', value: 'day' }] }}>
        <RequestProbe />
        <DataGridFilters />
      </DataGrid>
    </QueryClientProvider>,
  )

  screen.getByRole('button', { name: 'Añadir grupo de filtros' }).focus()
  await user.keyboard('{Enter}')
  const apply = screen.getByRole('button', { name: 'Aplicar grupo de filtros' })
  expect(apply).toBeDisabled()

  await user.selectOptions(screen.getByLabelText('Operador del grupo'), 'or')
  screen.getByRole('button', { name: 'Añadir regla' }).focus()
  await user.keyboard('{Enter}')
  const value = screen.getByLabelText('Valor del filtro')
  value.focus()
  await user.keyboard('Warm')
  apply.focus()
  await user.keyboard('{Enter}')

  const request = JSON.parse(screen.getByTestId('fresh-request').textContent!)
  expect(request.filters).toEqual([{ id: 'Name', operator: 'contains', value: 'day' }])
  expect(request.filterGroup).toEqual({
    operator: 'or',
    filters: [{ id: 'Name', operator: 'contains', value: 'Warm' }],
    groups: [],
  })
  expect(request.page).toBe(1)

  screen.getByRole('button', { name: 'Borrar filtros' }).focus()
  await user.keyboard('{Enter}')
  const cleared = JSON.parse(screen.getByTestId('fresh-request').textContent!)
  expect(cleared.filters).toEqual([])
  expect(cleared).not.toHaveProperty('filterGroup')
})

it('keeps the flat editor reachable by keyboard when a group exists', async () => {
  const user = userEvent.setup()
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  })
  render(
    <QueryClientProvider client={queryClient}>
      <DataGrid
        definition={definition}
        data={data}
        initialQuery={{
          filterGroup: { operator: 'and', filters: [{ id: 'Name', operator: 'contains', value: 'sun' }], groups: [] },
        }}
      >
        <RequestProbe />
        <DataGridFilters />
      </DataGrid>
    </QueryClientProvider>,
  )

  screen.getByRole('button', { name: 'Añadir filtro' }).focus()
  await user.keyboard('{Enter}')
  screen.getByLabelText('Columna del filtro').focus()
  screen.getByLabelText('Operador del filtro').focus()
  const value = screen.getByLabelText('Valor del filtro')
  value.focus()
  await user.keyboard('day')
  screen.getByRole('button', { name: 'Aplicar' }).focus()
  await user.keyboard('{Enter}')

  const request = JSON.parse(screen.getByTestId('fresh-request').textContent!)
  expect(request.filters).toEqual([{ id: 'Name', operator: 'contains', value: 'day' }])
  expect(request.filterGroup).toEqual({
    operator: 'and',
    filters: [{ id: 'Name', operator: 'contains', value: 'sun' }],
    groups: [],
  })
})

