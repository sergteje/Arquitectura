import { useUiLocale } from '@/lib/uiText'
import { localizeGridDefinition } from '../utils/localizeDefinition'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import type {
  GridDataResponse,
  GridDefinition,
  GridFilterEntry,
  GridFilterGroup,
  GridRow,
  GridRowSelectionState,
  GridSortEntry,
  GridView,
} from '../types/grid'
import type { DataTableRestAdapter } from '../adapters/rest/dataTableRestAdapter'
import { defaultRendererRegistry, type RendererRegistry } from '../renderers'
import { useGridData, useGridDefinition, useGridPreferences, useGridAdapter } from '../hooks'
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
import { resolveSelectedExportKey, resolveSelectedExportIdentity, type SelectedExportIdentity } from '../engine/selectionEngine'
import {
  arePreferencesEqual,
  preferencesFromState,
  reconcilePreferences,
  useGridPersistenceManager,
  type GridPersistenceOption,
} from '../persistence'
import {
  clampPageSize,
  copyFilterGroup,
  createDefaultQueryState,
  createDefaultVisualState,
  normalizeGroupBy,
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
  getChildRows?: (row: TData) => readonly TData[] | undefined
  searchDebounceMs?: number
  enabled?: boolean
  persistence?: GridPersistenceOption
}

export interface UseDataGridResult<TData extends GridRow = GridRow> {
  tableKey: string | null
  adapter?: DataTableRestAdapter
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
  resetPreferences: () => Promise<void>
  selectedRowIds: string[]
  selectedRowCount: number
  isRemoteData: boolean
  selectedExportKey: string | null
  selectedExportIdentity: SelectedExportIdentity | null
  allMatchingSelected: boolean
  selectAllMatching: () => void
  setPage: (page: number) => void
  setPageSize: (pageSize: number) => void
  setSearch: (search: string) => void
  setSorting: (sorting: GridSortEntry[]) => void
  toggleSort: (columnKey: string, options?: ToggleSortOptions) => void
  setFilters: (filters: GridFilterEntry[]) => void
  setFilterGroup: (group: GridFilterGroup | null) => void
  addFilter: (filter: GridFilterEntry) => void
  updateFilter: (filter: GridFilterEntry) => void
  removeFilter: (id: string) => void
  clearFilters: () => void
  setGroupBy: (columnKeys: string[]) => void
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
  getChildRows?: UseDataGridOptions<TData>['getChildRows']
  setActiveView: (view: GridView | null) => void
  applyView: (view: GridView) => void
}

interface GridInternalState {
  query: GridQueryState
  visual: GridVisualState
  definitionKey: string | null
  preferencesKey: string | null
  preferencesRevision: number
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
    adapter: providedAdapter,
    renderers = defaultRendererRegistry,
    initialQuery,
    initialVisual,
    rowIdKey = 'Id',
    searchDebounceMs = 250,
    enabled = true,
  } = options

  const locale = useUiLocale()
  const adapter = useGridAdapter({ adapter: providedAdapter })
  const shouldLoadDefinition = Boolean(tableKey) && !definition && enabled
  const definitionQuery = useGridDefinition(tableKey ?? '', {
    adapter,
    enabled: shouldLoadDefinition,
  })
  const persistence = useGridPersistenceManager({
    tableKey: tableKey ?? null,
    definition: definition ?? definitionQuery.data ?? null,
    persistence: options.persistence,
    adapter,
  })
  const shouldLoadPreferences =
    Boolean(tableKey) && !definition && enabled && !persistence.enabled
  const preferencesQuery = useGridPreferences(tableKey ?? '', {
    adapter,
    enabled: shouldLoadPreferences,
  })

  // A scoped grid must obtain its current server-authorized definition; never use a disk-only schema.
  const rawDefinition = definition ?? definitionQuery.data ?? (adapter.organizationScope ? null : persistence.cachedDefinition) ?? null
  const resolvedDefinition = useMemo(() => localizeGridDefinition(rawDefinition, locale), [rawDefinition, locale])
  const definitionKey = resolvedDefinition
    ? `${resolvedDefinition.tableKey}:${resolvedDefinition.definitionVersion}`
    : null

  const preferencesEnvelope = preferencesQuery.data
  const resolvedPreferences = persistence.enabled
    ? persistence.externalPreferences?.record?.preferences ?? null
    : preferencesEnvelope?.preferences ?? null
  const preferencesKey = persistence.enabled
    ? persistence.externalPreferences?.version ?? null
    : preferencesEnvelope
      ? `${definitionKey}:${preferencesEnvelope.revision}`
      : null
  const hasPreferencesEvent = persistence.enabled
    ? persistence.externalPreferences !== null
    : preferencesEnvelope !== undefined

  const [internalState, setInternalState] = useState<GridInternalState>(() => {
    const initialPreferences = persistence.enabled ? null : preferencesEnvelope?.preferences ?? null
    return {
      query: createDefaultQueryState(resolvedDefinition, initialPreferences, initialQuery),
      visual: createDefaultVisualState(resolvedDefinition, initialPreferences, initialVisual),
      definitionKey,
      preferencesKey: persistence.enabled
        ? null
        : preferencesEnvelope
          ? `${definitionKey}:${preferencesEnvelope.revision}`
          : null,
      preferencesRevision: 0,
    }
  })
  const [storedSelection, setSelection] = useState<GridSelectionState>({ rowSelection: {} })
  const [selectionScope, setSelectionScope] = useState('')
  const [allMatching, setAllMatching] = useState(false)
  const [view, setView] = useState<GridViewState>({ activeViewId: null, activeViewName: null })

  const definitionChanged =
    resolvedDefinition !== null && internalState.definitionKey !== definitionKey
  const preferencesEventChanged =
    resolvedDefinition !== null
    && hasPreferencesEvent
    && preferencesKey !== null
    && internalState.preferencesKey !== preferencesKey

  if (resolvedDefinition && (definitionChanged || preferencesEventChanged)) {
    const reconciled = resolvedPreferences
      ? reconcilePreferences(resolvedPreferences, resolvedDefinition)
      : null
    let nextQuery = internalState.query
    let nextVisual = internalState.visual

    if (definitionChanged) {
      nextQuery = createDefaultQueryState(resolvedDefinition, reconciled, initialQuery)
      nextVisual = createDefaultVisualState(resolvedDefinition, reconciled, initialVisual)
    } else if (preferencesEventChanged) {
      if (reconciled) {
        const current = preferencesFromState(
          internalState.visual,
          internalState.query,
          resolvedDefinition,
        )
        if (!arePreferencesEqual(current, reconciled)) {
          nextQuery = {
            ...internalState.query,
            page: 1,
            pageSize: reconciled.pageSize,
            sorting: reconciled.sorting.map((entry) => ({ id: entry.id, desc: entry.desc })),
          }
          nextVisual = createDefaultVisualState(resolvedDefinition, reconciled)
        }
      } else {
        nextQuery = createDefaultQueryState(resolvedDefinition, null, initialQuery)
        nextVisual = createDefaultVisualState(resolvedDefinition, null, initialVisual)
      }
    }

    setInternalState({
      ...internalState,
      query: nextQuery,
      visual: nextVisual,
      definitionKey,
      preferencesKey: hasPreferencesEvent
        ? preferencesKey
        : definitionChanged
          ? null
          : internalState.preferencesKey,
    })
  }

  const query = internalState.query
  const visual = internalState.visual
  // The page is intentionally excluded: explicit identities survive paging, not changed criteria.
  const scope = JSON.stringify([tableKey, definitionKey, rowIdKey, data === undefined, enabled, query.search, query.filters,
    query.filterGroup ?? null, query.groupBy, query.sorting, query.pageSize])
  const scopeChanged = selectionScope !== scope
  const selection = scopeChanged ? { rowSelection: {} } : storedSelection
  const allMatchingSelected = !scopeChanged && allMatching
  if (scopeChanged) {
    setSelectionScope(scope)
    setSelection({ rowSelection: {} })
    setAllMatching(false)
  }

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
  const setQueryAndTouchPreferences = useCallback(
    (updater: (previous: GridQueryState) => GridQueryState) => {
      setInternalState((previous) => ({
        ...previous,
        query: updater(previous.query),
        preferencesRevision: previous.preferencesRevision + 1,
      }))
    },
    [],
  )
  const setVisualAndTouchPreferences = useCallback(
    (updater: (previous: GridVisualState) => GridVisualState) => {
      setInternalState((previous) => ({
        ...previous,
        visual: updater(previous.visual),
        preferencesRevision: previous.preferencesRevision + 1,
      }))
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

  const selectedExportKey = resolveSelectedExportKey(resolvedDefinition, rowIdKey, shouldLoadData)
  const selectedExportIdentity = resolveSelectedExportIdentity(resolvedDefinition, selectedExportKey)
  const getRowId = useMemo(() => createRowIdGetter(rowIdKey, selectedExportIdentity ?? false), [rowIdKey, selectedExportIdentity])

  const setPage = useCallback((page: number) => {
    setQuery((previous) => ({ ...previous, page: Math.max(1, Math.trunc(page)) }))
  }, [setQuery])

  const setPageSize = useCallback(
    (pageSize: number) => {
      setQueryAndTouchPreferences((previous) => ({
        ...previous,
        page: 1,
        pageSize: clampPageSize(pageSize, resolvedDefinition),
      }))
    },
    [resolvedDefinition, setQueryAndTouchPreferences],
  )

  const setSearch = useCallback((search: string) => {
    setQuery((previous) => ({ ...previous, page: 1, search }))
  }, [setQuery])

  const setSorting = useCallback((sorting: GridSortEntry[]) => {
    setQueryAndTouchPreferences((previous) => {
      const nextSorting = previous.groupBy.length > 0
        ? sorting.filter((entry) => previous.groupBy.includes(entry.id))
        : sorting
      return {
        ...previous,
        page: 1,
        sorting: nextSorting.map((entry) => ({ id: entry.id, desc: entry.desc })),
      }
    })
  }, [setQueryAndTouchPreferences])

  const toggleSort = useCallback((columnKey: string, toggleOptions?: ToggleSortOptions) => {
    setQueryAndTouchPreferences((previous) => {
      if (previous.groupBy.length > 0 && !previous.groupBy.includes(columnKey)) {
        return previous
      }
      return {
        ...previous,
        page: 1,
        sorting: toggleSortEntry(previous.sorting, columnKey, toggleOptions),
      }
    })
  }, [setQueryAndTouchPreferences])

  const setFilters = useCallback((filters: GridFilterEntry[]) => {
    setQuery((previous) => ({
      ...previous,
      page: 1,
      filters: filters.map((entry) => ({ ...entry })),
    }))
  }, [setQuery])

  const setFilterGroup = useCallback((group: GridFilterGroup | null) => {
    setQuery((previous) => ({
      ...previous,
      page: 1,
      filterGroup: group ? copyFilterGroup(group) : null,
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
    setQuery((previous) => ({
      ...previous,
      page: 1,
      filters: clearFilterEntries(),
      ...(previous.filterGroup ? { filterGroup: null } : {}),
    }))
  }, [setQuery])

  const setGroupBy = useCallback((columnKeys: string[]) => {
    const normalized = normalizeGroupBy(columnKeys)
    if (normalized.length > 0 && resolvedDefinition) {
      const known = new Set(resolvedDefinition.columns.map((column) => column.key.toLowerCase()))
      if (normalized.some((key) => !known.has(key.toLowerCase()))) {
        return
      }
    }
    setQuery((previous) => ({
      ...previous,
      page: 1,
      sorting: [],
      groupBy: normalized,
    }))
  }, [resolvedDefinition, setQuery])

  const setColumnVisibility = useCallback(
    (key: string, visible: boolean) => {
      const column = resolvedDefinition?.columns.find((item) => item.key === key)
      if (resolvedDefinition && !column) {
        return
      }

      const nextVisible = column?.alwaysVisible ? true : visible
      setVisualAndTouchPreferences((previous) => ({
        ...previous,
        columnVisibility: { ...previous.columnVisibility, [key]: nextVisible },
      }))
    },
    [resolvedDefinition, setVisualAndTouchPreferences],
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

      setVisualAndTouchPreferences((previous) => ({
        ...previous,
        columnVisibility: {
          ...previous.columnVisibility,
          [key]: previous.columnVisibility[key] === false,
        },
      }))
    },
    [resolvedDefinition, setVisualAndTouchPreferences],
  )

  const setColumnOrder = useCallback(
    (order: string[]) => {
      if (!resolvedDefinition) {
        setVisualAndTouchPreferences((previous) => ({ ...previous, columnOrder: [...order] }))
        return
      }

      const knownKeys = new Set(resolvedDefinition.columns.map((column) => column.key))
      const filtered = order.filter((key) => knownKeys.has(key))
      for (const column of createEngineColumns(resolvedDefinition)) {
        if (!filtered.includes(column.key)) {
          filtered.push(column.key)
        }
      }
      setVisualAndTouchPreferences((previous) => ({ ...previous, columnOrder: filtered }))
    },
    [resolvedDefinition, setVisualAndTouchPreferences],
  )

  const moveColumn = useCallback((key: string, toIndex: number) => {
    setVisualAndTouchPreferences((previous) => {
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
  }, [setVisualAndTouchPreferences])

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
      setVisualAndTouchPreferences((previous) => ({
        ...previous,
        columnSizing: { ...previous.columnSizing, [key]: clamped },
      }))
    },
    [resolvedDefinition, setVisualAndTouchPreferences],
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

      setVisualAndTouchPreferences((previous) => {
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
    [resolvedDefinition, setVisualAndTouchPreferences],
  )

  const setDensity = useCallback((density: GridVisualState['density']) => {
    setVisualAndTouchPreferences((previous) => ({ ...previous, density }))
  }, [setVisualAndTouchPreferences])

  const selectionReady = query.search === debouncedSearch && !dataQuery.isPlaceholderData
  const toggleRowSelection = useCallback((rowId: string) => {
    if (!selectionReady || allMatchingSelected) return
    setSelection((previous) => ({
      rowSelection: toggleSelectionState(previous.rowSelection, rowId),
    }))
  }, [selectionReady, allMatchingSelected])

  const setRowSelected = useCallback((rowId: string, selected: boolean) => {
    if (!selectionReady || allMatchingSelected) return
    setSelection((previous) => ({
      rowSelection: setRowSelection(previous.rowSelection, rowId, selected),
    }))
  }, [selectionReady, allMatchingSelected])

  const setRowSelectionState = useCallback((rowSelection: GridRowSelectionState) => {
    if (!selectionReady || allMatchingSelected) return
    setSelection({ rowSelection: { ...rowSelection } })
  }, [selectionReady, allMatchingSelected])

  const selectPageRows = useCallback(
    (selected: boolean) => {
      if (!selectionReady || allMatchingSelected) return
      const items = resolvedData?.items ?? []
      const rowIds = items.map((row, index) => getRowId(row, index))
      setSelection((previous) => ({
        rowSelection: setRowsSelection(previous.rowSelection, rowIds, selected),
      }))
    },
    [getRowId, resolvedData, selectionReady, allMatchingSelected],
  )

  const clearSelection = useCallback(() => {
    setAllMatching(false)
    setSelection({ rowSelection: clearSelectionState() })
  }, [])

  const selectAllMatching = useCallback(() => {
    if (!selectionReady || !resolvedData?.totalCount || query.groupBy.length > 0) return
    setSelection({ rowSelection: {} })
    setAllMatching(true)
  }, [selectionReady, resolvedData, query.groupBy])

  const applyView = useCallback(
    (nextView: GridView) => {
      setView({ activeViewId: nextView.id, activeViewName: nextView.name })
      const configuration = nextView.configuration ?? {}
      const hasQueryOverrides =
        configuration.filters !== undefined
        || configuration.filterGroup !== undefined
        || configuration.search !== undefined
        || configuration.sorting !== undefined
        || configuration.groupBy !== undefined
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
          if (configuration.filterGroup !== undefined || (configuration.filters != null && previous.filterGroup)) {
            next.filterGroup = configuration.filterGroup ? copyFilterGroup(configuration.filterGroup) : null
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
          if (configuration.groupBy !== undefined) {
            const groupBy = normalizeGroupBy(configuration.groupBy)
            next.groupBy = groupBy
            if (next.groupBy.length > 0) {
              next.sorting = next.sorting.filter((entry) => next.groupBy.includes(entry.id))
            }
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

  const persistedPreferencesRevisionRef = useRef(0)
  const persistenceEnabled = persistence.enabled
  const savePersistedPreferences = persistence.savePreferences
  useEffect(() => {
    if (!persistenceEnabled || !resolvedDefinition) {
      return
    }

    const revision = internalState.preferencesRevision
    if (revision === 0 || persistedPreferencesRevisionRef.current === revision) {
      return
    }

    persistedPreferencesRevisionRef.current = revision
    savePersistedPreferences(preferencesFromState(visual, query, resolvedDefinition))
  }, [
    internalState.preferencesRevision,
    persistenceEnabled,
    query,
    resolvedDefinition,
    savePersistedPreferences,
    visual,
  ])

  const selectedRowIds = useMemo(() => selectionToIds(selection.rowSelection), [selection.rowSelection])
  const selectedRowCount = allMatchingSelected ? resolvedData?.totalCount ?? 0 : countSelectedRows(selection.rowSelection)

  const isLoading =
    (!resolvedDefinition && definitionQuery.isLoading)
    || (data === undefined && resolvedDefinition !== null && dataQuery.isLoading)
  const isFetching =
    definitionQuery.isFetching || preferencesQuery.isFetching || dataQuery.isFetching
  const definitionError = resolvedDefinition ? null : definitionQuery.error
  const error = definitionError ?? preferencesQuery.error ?? dataQuery.error ?? null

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
    tableKey: tableKey ?? null,
    adapter,
    definition: resolvedDefinition,
    data: resolvedData,
    query,
    visual,
    selection,
    view,
    sync: persistence.sync,
    queryRequest,
    columns,
    renderers,
    isLoading,
    isFetching,
    error,
    refetch,
    resetPreferences: persistence.resetPreferences,
    selectedRowIds,
    selectedRowCount,
    isRemoteData: shouldLoadData,
    selectedExportKey,
    selectedExportIdentity,
    allMatchingSelected,
    selectAllMatching,
    setPage,
    setPageSize,
    setSearch,
    setSorting,
    toggleSort,
    setFilters,
    setFilterGroup,
    addFilter,
    updateFilter,
    removeFilter,
    clearFilters,
    setGroupBy,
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
    getChildRows: options.getChildRows,
    setActiveView,
    applyView,
  }
}
