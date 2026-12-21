import { renderHook } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import {
  activeFilterCount,
  addOrUpdateFilter,
  applyFiltersUpdater,
  applyPaginationUpdater,
  applySortingUpdater,
  canGoNext,
  canGoPrevious,
  clampPage,
  clearFilters,
  createEngineColumnMap,
  createEngineColumns,
  getRowId,
  hasActiveFilters,
  isRowSelected,
  paginationFromQuery,
  paginationToQuery,
  removeFilter,
  selectedCount,
  selectionToIds,
  setRowSelection,
  setRowsSelection,
  setSortEntry,
  sortingFromQuery,
  sortingToQuery,
  toggleRowSelection,
  toggleSortEntry,
  totalPages,
  useGridTableEngine,
} from '@/components/data-grid/engine'
import type { GridDataResponse, GridDefinition, GridFilterEntry } from '@/components/data-grid/types'
import type { GridQueryState, GridSelectionState, GridVisualState } from '@/components/data-grid/core/state'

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
      allowedOperators: ['contains', 'equals'],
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
      resizable: true,
      reorderable: true,
      pinnable: true,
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

describe('grid engine', () => {
  it('maps definition columns in order and keeps only server columns', () => {
    const columns = createEngineColumns(definition)
    expect(columns.map((column) => column.key)).toEqual(['Id', 'Summary'])
    expect(createEngineColumnMap(columns).get('Summary')?.width).toBe(160)
  })

  it('converts sorting state and toggles entries', () => {
    expect(sortingFromQuery([{ id: 'Date', desc: true }])).toEqual([{ id: 'Date', desc: true }])
    expect(sortingToQuery([{ id: 'Date', desc: false }])).toEqual([{ id: 'Date', desc: false }])
    expect(
      applySortingUpdater([{ id: 'Date', desc: false }], (previous) => [
        ...previous,
        { id: 'Summary', desc: true },
      ]),
    ).toEqual([
      { id: 'Date', desc: false },
      { id: 'Summary', desc: true },
    ])

    expect(toggleSortEntry([], 'Date')).toEqual([{ id: 'Date', desc: false }])
    expect(toggleSortEntry([{ id: 'Date', desc: false }], 'Date')).toEqual([{ id: 'Date', desc: true }])
    expect(toggleSortEntry([{ id: 'Date', desc: true }], 'Date')).toEqual([])
    expect(toggleSortEntry([{ id: 'Date', desc: false }], 'Summary', { multi: true })).toEqual([
      { id: 'Date', desc: false },
      { id: 'Summary', desc: false },
    ])
    expect(toggleSortEntry([{ id: 'Date', desc: true }], 'Date', { enableSortingRemoval: false })).toEqual([
      { id: 'Date', desc: false },
    ])
    expect(setSortEntry([{ id: 'Date', desc: false }], 'Summary', true)).toEqual([
      { id: 'Summary', desc: true },
    ])
    expect(setSortEntry([{ id: 'Date', desc: false }], 'Summary', true, true)).toEqual([
      { id: 'Date', desc: false },
      { id: 'Summary', desc: true },
    ])
  })

  it('adds, updates, removes and clears filters', () => {
    const first: GridFilterEntry = { id: 'Summary', operator: 'contains', value: 'sun' }
    const updated: GridFilterEntry = { id: 'Summary', operator: 'equals', value: 'Warm' }
    const second: GridFilterEntry = { id: 'Id', operator: 'equals', value: 1 }

    expect(addOrUpdateFilter([], first)).toEqual([first])
    expect(addOrUpdateFilter([first], updated)).toEqual([updated])
    expect(addOrUpdateFilter([first], second)).toEqual([first, second])
    expect(applyFiltersUpdater([first], () => [second])).toEqual([second])
    expect(removeFilter([first, second], 'Summary')).toEqual([second])
    expect(clearFilters()).toEqual([])
    expect(hasActiveFilters([])).toBe(false)
    expect(hasActiveFilters([first])).toBe(true)
    expect(activeFilterCount([first, second])).toBe(2)
  })

  it('converts pagination state and clamps pages', () => {
    expect(paginationFromQuery({ page: 3, pageSize: 20 })).toEqual({
      pageIndex: 2,
      pageSize: 20,
    })
    expect(paginationToQuery({ pageIndex: 2, pageSize: 20 })).toEqual({
      page: 3,
      pageSize: 20,
    })
    expect(
      applyPaginationUpdater({ page: 1, pageSize: 20 }, (previous) => ({
        ...previous,
        pageIndex: 1,
      })),
    ).toEqual({ page: 2, pageSize: 20 })
    expect(totalPages(0, 20)).toBe(0)
    expect(totalPages(41, 20)).toBe(3)
    expect(clampPage(0, 3)).toBe(1)
    expect(clampPage(9, 3)).toBe(3)
    expect(clampPage(2, 0)).toBe(1)
    expect(canGoNext(1, 2)).toBe(true)
    expect(canGoNext(2, 2)).toBe(false)
    expect(canGoPrevious(1)).toBe(false)
    expect(canGoPrevious(2)).toBe(true)
  })

  it('handles row ids and selection state', () => {
    expect(getRowId({ Id: 7 }, 0)).toBe('7')
    expect(getRowId({}, 4)).toBe('4')
    expect(getRowId({ Code: 'abc' }, 0, 'Code')).toBe('abc')

    const selected = setRowSelection({}, '1', true)
    expect(selected).toEqual({ '1': true })
    expect(isRowSelected(selected, '1')).toBe(true)
    expect(selectionToIds(selected)).toEqual(['1'])
    expect(selectedCount(selected)).toBe(1)

    const toggled = toggleRowSelection(selected, '1')
    expect(toggled).toEqual({})
    const multiple = setRowsSelection({ '1': true }, ['2', '3'], true)
    expect(selectionToIds(multiple)).toEqual(['1', '2', '3'])
    expect(setRowsSelection(multiple, ['2'], false)).toEqual({ '1': true, '3': true })
  })

  it('wraps TanStack Table with manual server-side state', () => {
    const query: GridQueryState = {
      page: 1,
      pageSize: 20,
      search: '',
      sorting: [{ id: 'Date', desc: true }],
      filters: [],
    }
    const visual: GridVisualState = {
      columnVisibility: { Id: true, Summary: true },
      columnOrder: ['Id', 'Summary'],
      columnSizing: {},
      columnPinning: { left: [], right: [] },
      density: 'comfortable',
    }
    const selection: GridSelectionState = { rowSelection: {} }

    const { result } = renderHook(() =>
      useGridTableEngine({ definition, data, query, visual, selection }),
    )

    expect(result.current.getRowModel().rows).toHaveLength(2)
    expect(result.current.getRowModel().rows[0].original).toEqual({ Id: 1, Summary: 'Warm' })
    expect(result.current.state.sorting).toEqual([{ id: 'Date', desc: true }])
    expect(result.current.state.pagination).toEqual({ pageIndex: 0, pageSize: 20 })
  })
})
