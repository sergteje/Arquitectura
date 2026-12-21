import { useCallback, useMemo, useState } from 'react'
import type {
  GridDataResponse,
  GridDefinition,
  GridFilterEntry,
  GridRow,
  GridRowSelectionState,
  GridSortEntry,
  GridView,
} from '../types/grid'
import type { DataTableRestAdapter } from '../adapters/rest/dataTableRestAdapter'
import { defaultRendererRegistry, type RendererRegistry } from '../renderers'
import { useGridData, useGridDefinition, useGridPreferences } from '../hooks'
import {
  createEngineColumns,
  clearFilters as clearFilterEntries,
  addOrUpdateFilter,
  clearSelection as clearSelectionState,
  createRowIdGetter,
  removeFilter as removeFilterEntry,
  totalPages as paginationEngineTotalPages,
  selectedCount as countSelectedRows,
  selectionToIds,
  setRowSelection,
  setRowsSelection,
  toggleRowSelection as toggleSelectionState,
  toggleSortEntry,
  type ToggleSortOptions,
} from '../engine'
import { useDebouncedValue } from '../utils'
import {
  clampPageSize,
  createDefaultQueryState,
  createDefaultVisualState,
  toGridQueryRequest,
  type GridQueryState,
  type GridSelectionState,
  type GridSyncState,
  type GridViewState,
  type GridVisualState,
} from './state'

export interface UseDataGridOptions<TData extends GridRow = GridRow> {
  tableKey?: string
  definition?: GridDefinition | null
  data?: GridDataResponse<TData> | TData[] | null
  adapter?: DataTableRestAdapter
  renderers?: RendererRegistry
  initialQuery?: Partial<GridQueryState>
  initialVisual?: Partial<GridVisualState>
  rowIdKey?: string
  searchDebounceMs?: number
  enabled?: boolean
  persistence?: unknown
}

export interface UseDataGridResult<TData extends GridRow = GridRow> {
  definition: GridDefinition | null
  data: GridDataResponse<TData> | null
  query: GridQueryState
  visual: GridVisualState
  selection: GridSelectionState
  view: GridViewState
  sync: GridSyncState
  queryRequest: ReturnType<typeof toGridQueryRequest>
  columns: ReturnType<typeof createEngineColumns>
  renderers: RendererRegistry
  isLoading: boolean
  isFetching: boolean
  error: Error | null
  refetch: () => void
  selectedRowIds: string[]
  selectedRowCount: number
  setPage: (page: number) => void
  setPageSize: (pageSize: number) => void
  setSearch: (search: string) => void
  setSorting: (sorting: GridSortEntry[]) => void
  toggleSort: (columnKey: string, options?: ToggleSortOptions) => void
  setFilters: (filters: GridFilterEntry[]) => void
  addFilter: (filter: GridFilterEntry) => void
  updateFilter: (filter: GridFilterEntry) => void
  removeFilter: (id: string) => void
  clearFilters: () => void
  setColumnVisibility: (key: string, visible: boolean) => void
  toggleColumnVisibility: (key: string) => void
  setColumnOrder: (order: string[]) => void
  moveColumn: (key: string, toIndex: number) => void
  setColumnWidth: (key: string, width: number) => void
  setColumnPinned: (key: string, side: 'left' | 'right' | null) => void
  setDensity: (density: GridVisualState['density']) => void
  toggleRowSelection: (rowId: string) => void
  setRowSelected: (rowId: string, selected: boolean) => void
  setRowSelectionState: (rowSelection: GridRowSelectionState) => void
  selectPageRows: (selected: boolean) => void
  clearSelection: () => void
  getRowId: (row: TData, index: number) => string
  setActiveView: (view: GridView | null) => void
  applyView: (view: GridView) => void
}

interface GridInternalState {
  query: GridQueryState
  visual: GridVisualState
  definitionKey: string | null
  preferencesKey: string | null
}

function normalizeProvidedData<TData extends GridRow>(
  data: GridDataResponse<TData> | TData[],
  page: number,
  pageSize: number,
): GridDataResponse<TData> {
  if (!Array.isArray(data)) {
    return data
  }

  const totalCount = data.length
  const pages = paginationEngineTotalPages(totalCount, pageSize)
  return {
    items: data,
    page,
    pageSize,
    totalCount,
    totalPages: pages,
    hasNextPage: page < pages,
    hasPreviousPage: page > 1,
  }
}

export function useDataGrid<TData extends GridRow = GridRow>(
  options: UseDataGridOptions<TData>,
): UseDataGridResult<TData> {
  const {
    tableKey,
    definition,
    data,
    adapter,
    renderers = defaultRendererRegistry,
    initialQuery,
    initialVisual,
    rowIdKey = 'Id',
    searchDebounceMs = 250,
    enabled = true,
  } = options

  const shouldLoadDefinition = Boolean(tableKey) && !definition && enabled
  const shouldLoadPreferences = Boolean(tableKey) && !definition && enabled
  const definitionQuery = useGridDefinition(tableKey ?? '', {
    adapter,
    enabled: shouldLoadDefinition,
  })
  const preferencesQuery = useGridPreferences(tableKey ?? '', {
    adapter,
    enabled: shouldLoadPreferences,
  })

  const resolvedDefinition = definition ?? definitionQuery.data ?? null
  const definitionKey = resolvedDefinition
    ? `${resolvedDefinition.tableKey}:${resolvedDefinition.definitionVersion}`
    : null

  const [internalState, setInternalState] = useState<GridInternalState>(() => {
    const preferencesEnvelope = preferencesQuery.data
    const preferences = preferencesEnvelope?.preferences ?? null
    return {
      query: createDefaultQueryState(resolvedDefinition, preferences, initialQuery),
      visual: createDefaultVisualState(resolvedDefinition, preferences, initialVisual),
      definitionKey,
      preferencesKey: preferencesEnvelope
        ? `${definitionKey}:${preferencesEnvelope.revision}`
        : null,
    }
  })
  const [selection, setSelection] = useState<GridSelectionState>({ rowSelection: {} })
  const [view, setView] = useState<GridViewState>({ activeViewId: null, activeViewName: null })
  const [sync] = useState<GridSyncState>({ status: 'synced', error: null })

  const preferencesEnvelope = preferencesQuery.data
  const resolvedPreferences = preferencesEnvelope?.preferences ?? null
  const preferencesKey = preferencesEnvelope
    ? `${definitionKey}:${preferencesEnvelope.revision}`
    : null

  if (
    resolvedDefinition
    && (internalState.definitionKey !== definitionKey
      || (resolvedPreferences && internalState.preferencesKey !== preferencesKey))
  ) {
    const definitionChanged = internalState.definitionKey !== definitionKey
    const nextQuery = definitionChanged
      ? createDefaultQueryState(resolvedDefinition, resolvedPreferences, initialQuery)
      : resolvedPreferences
        ? {
            ...internalState.query,
            page: 1,
            pageSize: clampPageSize(resolvedPreferences.pageSize, resolvedDefinition),
            sorting: resolvedPreferences.sorting.map((entry) => ({
              id: entry.id,
              desc: entry.desc,
            })),
          }
        : internalState.query
    const nextVisual = definitionChanged
      ? createDefaultVisualState(resolvedDefinition, resolvedPreferences, initialVisual)
      : resolvedPreferences
        ? createDefaultVisualState(resolvedDefinition, resolvedPreferences)
        : internalState.visual
    setInternalState({
      query: nextQuery,
      visual: nextVisual,
      definitionKey,
      preferencesKey: preferencesKey ?? internalState.preferencesKey,
    })
  }

  const query = internalState.query
  const visual = internalState.visual
  const setQuery = useCallback(
    (updater: (previous: GridQueryState) => GridQueryState) => {
      setInternalState((previous) => ({ ...previous, query: updater(previous.query) }))
    },
    [],
  )
  const setVisual = useCallback(
    (updater: (previous: GridVisualState) => GridVisualState) => {
      setInternalState((previous) => ({ ...previous, visual: updater(previous.visual) }))
    },
    [],
  )

  const debouncedSearch = useDebouncedValue(query.search, searchDebounceMs)
  const queryRequest = useMemo(
    () => toGridQueryRequest(query, debouncedSearch),
    [query, debouncedSearch],
  )

  const shouldLoadData =
    Boolean(tableKey) && data === undefined && enabled && resolvedDefinition !== null
  const dataQuery = useGridData<TData>(tableKey ?? '', queryRequest, {
    adapter,
    enabled: shouldLoadData,
  })

  const resolvedData = useMemo<GridDataResponse<TData> | null>(() => {
    if (data !== undefined && data !== null) {
      return normalizeProvidedData(data, query.page, query.pageSize)
    }
    return dataQuery.data ?? null
  }, [data, dataQuery.data, query.page, query.pageSize])

  const columns = useMemo(
    () => (resolvedDefinition ? createEngineColumns(resolvedDefinition) : []),
    [resolvedDefinition],
  )

  const getRowId = useMemo(() => createRowIdGetter(rowIdKey), [rowIdKey])

  const setPage = useCallback((page: number) => {
    setQuery((previous) => ({ ...previous, page: Math.max(1, Math.trunc(page)) }))
  }, [setQuery])

  const setPageSize = useCallback(
    (pageSize: number) => {
      setQuery((previous) => ({
        ...previous,
        page: 1,
        pageSize: clampPageSize(pageSize, resolvedDefinition),
      }))
    },
    [resolvedDefinition, setQuery],
  )

  const setSearch = useCallback((search: string) => {
    setQuery((previous) => ({ ...previous, page: 1, search }))
  }, [setQuery])

  const setSorting = useCallback((sorting: GridSortEntry[]) => {
    setQuery((previous) => ({
      ...previous,
      page: 1,
      sorting: sorting.map((entry) => ({ id: entry.id, desc: entry.desc })),
    }))
  }, [setQuery])

  const toggleSort = useCallback((columnKey: string, toggleOptions?: ToggleSortOptions) => {
    setQuery((previous) => ({
      ...previous,
      page: 1,
      sorting: toggleSortEntry(previous.sorting, columnKey, toggleOptions),
    }))
  }, [setQuery])

  const setFilters = useCallback((filters: GridFilterEntry[]) => {
    setQuery((previous) => ({
      ...previous,
      page: 1,
      filters: filters.map((entry) => ({ ...entry })),
    }))
  }, [setQuery])

  const addFilter = useCallback((filter: GridFilterEntry) => {
    setQuery((previous) => ({
      ...previous,
      page: 1,
      filters: addOrUpdateFilter(previous.filters, filter),
    }))
  }, [setQuery])

  const updateFilter = useCallback((filter: GridFilterEntry) => {
    setQuery((previous) => ({
      ...previous,
      page: 1,
      filters: addOrUpdateFilter(previous.filters, filter),
    }))
  }, [setQuery])

  const removeFilter = useCallback((id: string) => {
    setQuery((previous) => ({
      ...previous,
      page: 1,
      filters: removeFilterEntry(previous.filters, id),
    }))
  }, [setQuery])

  const clearFilters = useCallback(() => {
    setQuery((previous) => ({ ...previous, page: 1, filters: clearFilterEntries() }))
  }, [setQuery])

  const setColumnVisibility = useCallback(
    (key: string, visible: boolean) => {
      const column = resolvedDefinition?.columns.find((item) => item.key === key)
      if (resolvedDefinition && !column) {
        return
      }

      const nextVisible = column?.alwaysVisible ? true : visible
      setVisual((previous) => ({
        ...previous,
        columnVisibility: { ...previous.columnVisibility, [key]: nextVisible },
      }))
    },
    [resolvedDefinition, setVisual],
  )

  const toggleColumnVisibility = useCallback(
    (key: string) => {
      const column = resolvedDefinition?.columns.find((item) => item.key === key)
      if (resolvedDefinition && !column) {
        return
      }
      if (column?.alwaysVisible) {
        return
      }

      setVisual((previous) => ({
        ...previous,
        columnVisibility: {
          ...previous.columnVisibility,
          [key]: previous.columnVisibility[key] === false,
        },
      }))
    },
    [resolvedDefinition, setVisual],
  )

  const setColumnOrder = useCallback(
    (order: string[]) => {
      if (!resolvedDefinition) {
        setVisual((previous) => ({ ...previous, columnOrder: [...order] }))
        return
      }

      const knownKeys = new Set(resolvedDefinition.columns.map((column) => column.key))
      const filtered = order.filter((key) => knownKeys.has(key))
      for (const column of createEngineColumns(resolvedDefinition)) {
        if (!filtered.includes(column.key)) {
          filtered.push(column.key)
        }
      }
      setVisual((previous) => ({ ...previous, columnOrder: filtered }))
    },
    [resolvedDefinition, setVisual],
  )

  const moveColumn = useCallback((key: string, toIndex: number) => {
    setVisual((previous) => {
      const fromIndex = previous.columnOrder.indexOf(key)
      if (fromIndex === -1) {
        return previous
      }

      const nextOrder = [...previous.columnOrder]
      nextOrder.splice(fromIndex, 1)
      const boundedIndex = Math.min(Math.max(0, toIndex), nextOrder.length)
      nextOrder.splice(boundedIndex, 0, key)
      return { ...previous, columnOrder: nextOrder }
    })
  }, [setVisual])

  const setColumnWidth = useCallback(
    (key: string, width: number) => {
      const column = resolvedDefinition?.columns.find((item) => item.key === key)
      if (resolvedDefinition && !column) {
        return
      }
      if (column && !column.resizable) {
        return
      }

      const minimum = column?.minWidth ?? 40
      const maximum = column?.maxWidth ?? Number.MAX_SAFE_INTEGER
      const clamped = Math.min(Math.max(minimum, Math.round(width)), maximum)
      setVisual((previous) => ({
        ...previous,
        columnSizing: { ...previous.columnSizing, [key]: clamped },
      }))
    },
    [resolvedDefinition, setVisual],
  )

  const setColumnPinned = useCallback(
    (key: string, side: 'left' | 'right' | null) => {
      const column = resolvedDefinition?.columns.find((item) => item.key === key)
      if (resolvedDefinition && !column) {
        return
      }
      if (column && !column.pinnable && side !== null) {
        return
      }

      setVisual((previous) => {
        const left = previous.columnPinning.left.filter((item) => item !== key)
        const right = previous.columnPinning.right.filter((item) => item !== key)
        if (side === 'left') {
          left.push(key)
        } else if (side === 'right') {
          right.push(key)
        }
        return { ...previous, columnPinning: { left, right } }
      })
    },
    [resolvedDefinition, setVisual],
  )

  const setDensity = useCallback((density: GridVisualState['density']) => {
    setVisual((previous) => ({ ...previous, density }))
  }, [setVisual])

  const toggleRowSelection = useCallback((rowId: string) => {
    setSelection((previous) => ({
      rowSelection: toggleSelectionState(previous.rowSelection, rowId),
    }))
  }, [])

  const setRowSelected = useCallback((rowId: string, selected: boolean) => {
    setSelection((previous) => ({
      rowSelection: setRowSelection(previous.rowSelection, rowId, selected),
    }))
  }, [])

  const setRowSelectionState = useCallback((rowSelection: GridRowSelectionState) => {
    setSelection({ rowSelection: { ...rowSelection } })
  }, [])

  const selectPageRows = useCallback(
    (selected: boolean) => {
      const items = resolvedData?.items ?? []
      const rowIds = items.map((row, index) => getRowId(row, index))
      setSelection((previous) => ({
        rowSelection: setRowsSelection(previous.rowSelection, rowIds, selected),
      }))
    },
    [getRowId, resolvedData],
  )

  const clearSelection = useCallback(() => {
    setSelection({ rowSelection: clearSelectionState() })
  }, [])

  const applyView = useCallback(
    (nextView: GridView) => {
      setView({ activeViewId: nextView.id, activeViewName: nextView.name })
      const configuration = nextView.configuration ?? {}
      const hasQueryOverrides =
        configuration.filters !== undefined
        || configuration.search !== undefined
        || configuration.sorting !== undefined
        || configuration.pageSize !== undefined
        || configuration.density !== undefined
        || configuration.columns !== undefined

      if (hasQueryOverrides) {
        setQuery((previous) => {
          const next = { ...previous }
          let resetsPage = false
          if (configuration.filters !== undefined && configuration.filters !== null) {
            next.filters = configuration.filters.map((entry) => ({ ...entry }))
            resetsPage = true
          }
          if (configuration.search !== undefined) {
            next.search = configuration.search ?? ''
            resetsPage = true
          }
          if (configuration.sorting !== undefined && configuration.sorting !== null) {
            next.sorting = configuration.sorting.map((entry) => ({ id: entry.id, desc: entry.desc }))
            resetsPage = true
          }
          if (configuration.pageSize !== undefined && configuration.pageSize !== null) {
            next.pageSize = clampPageSize(configuration.pageSize, resolvedDefinition)
            resetsPage = true
          }
          if (resetsPage) {
            next.page = 1
          }
          return next
        })
      }

      if (configuration.columns !== undefined || configuration.density !== undefined) {
        setVisual((previous) => {
          const next: GridVisualState = {
            ...previous,
            columnVisibility: { ...previous.columnVisibility },
            columnSizing: { ...previous.columnSizing },
            columnPinning: {
              left: [...previous.columnPinning.left],
              right: [...previous.columnPinning.right],
            },
          }

          if (configuration.columns !== undefined && configuration.columns !== null) {
            const known = new Map(
              (resolvedDefinition?.columns ?? []).map((column) => [column.key, column]),
            )
            const sortedColumns = [...configuration.columns].sort(
              (left, right) => left.order - right.order,
            )
            const orderedKeys = sortedColumns
              .map((preference) => preference.key)
              .filter((key) => known.size === 0 || known.has(key))
            for (const columnKey of previous.columnOrder) {
              if (!orderedKeys.includes(columnKey) && (known.size === 0 || known.has(columnKey))) {
                orderedKeys.push(columnKey)
              }
            }
            next.columnOrder = orderedKeys

            for (const preference of configuration.columns) {
              const column = known.get(preference.key)
              if (known.size > 0 && !column) {
                continue
              }
              next.columnVisibility[preference.key] = column?.alwaysVisible
                ? true
                : preference.visible
              if (preference.width !== null && preference.width !== undefined) {
                next.columnSizing[preference.key] = preference.width
              }
              next.columnPinning.left = next.columnPinning.left.filter(
                (item) => item !== preference.key,
              )
              next.columnPinning.right = next.columnPinning.right.filter(
                (item) => item !== preference.key,
              )
              if (preference.pinned === 'left' && (column?.pinnable ?? true)) {
                next.columnPinning.left.push(preference.key)
              } else if (preference.pinned === 'right' && (column?.pinnable ?? true)) {
                next.columnPinning.right.push(preference.key)
              }
            }
          }

          if (configuration.density !== undefined && configuration.density !== null) {
            next.density = configuration.density
          }

          return next
        })
      }
    },
    [resolvedDefinition, setQuery, setVisual],
  )

  const setActiveView = useCallback(
    (nextView: GridView | null) => {
      if (!nextView) {
        setView({ activeViewId: null, activeViewName: null })
        return
      }
      applyView(nextView)
    },
    [applyView],
  )

  const selectedRowIds = useMemo(() => selectionToIds(selection.rowSelection), [selection.rowSelection])
  const selectedRowCount = useMemo(
    () => countSelectedRows(selection.rowSelection),
    [selection.rowSelection],
  )

  const isLoading =
    (!definition && definitionQuery.isLoading)
    || (data === undefined && resolvedDefinition !== null && dataQuery.isLoading)
  const isFetching =
    definitionQuery.isFetching || preferencesQuery.isFetching || dataQuery.isFetching
  const error = definitionQuery.error ?? preferencesQuery.error ?? dataQuery.error ?? null

  const refetchDefinition = definitionQuery.refetch
  const refetchPreferences = preferencesQuery.refetch
  const refetchData = dataQuery.refetch
  const refetch = useCallback(() => {
    if (shouldLoadDefinition) {
      void refetchDefinition()
    }
    if (shouldLoadPreferences) {
      void refetchPreferences()
    }
    if (shouldLoadData) {
      void refetchData()
    }
  }, [
    refetchData,
    refetchDefinition,
    refetchPreferences,
    shouldLoadData,
    shouldLoadDefinition,
    shouldLoadPreferences,
  ])

  return {
    definition: resolvedDefinition,
    data: resolvedData,
    query,
    visual,
    selection,
    view,
    sync,
    queryRequest,
    columns,
    renderers,
    isLoading,
    isFetching,
    error,
    refetch,
    selectedRowIds,
    selectedRowCount,
    setPage,
    setPageSize,
    setSearch,
    setSorting,
    toggleSort,
    setFilters,
    addFilter,
    updateFilter,
    removeFilter,
    clearFilters,
    setColumnVisibility,
    toggleColumnVisibility,
    setColumnOrder,
    moveColumn,
    setColumnWidth,
    setColumnPinned,
    setDensity,
    toggleRowSelection,
    setRowSelected,
    setRowSelectionState,
    selectPageRows,
    clearSelection,
    getRowId,
    setActiveView,
    applyView,
  }
}
