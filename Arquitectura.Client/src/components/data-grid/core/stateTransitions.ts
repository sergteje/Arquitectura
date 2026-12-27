import type { GridDefinition, GridPreferences, GridSortEntry, GridViewConfiguration } from '../types/grid'
import { clearFilters } from '../engine/filteringEngine'
import { toggleSortEntry, type ToggleSortOptions } from '../engine/sortingEngine'
import { arePreferencesEqual, preferencesFromState, reconcilePreferences } from '../persistence/reconciliation'
import {
  clampPageSize,
  copyFilterGroup,
  copyFilters,
  copySorting,
  createDefaultQueryState,
  createDefaultVisualState,
  normalizeGroupBy,
  type GridQueryState,
  type GridVisualState,
} from './state'

export interface GridInternalState {
  query: GridQueryState
  visual: GridVisualState
  definitionKey: string | null
  preferencesKey: string | null
  preferencesRevision: number
}

export function reconcileGridState(previous: GridInternalState, inputs: {
  resolvedDefinition: GridDefinition | null
  definitionKey: string | null
  resolvedPreferences: GridPreferences | null
  preferencesKey: string | null
  hasPreferencesEvent: boolean
  initialQuery?: Partial<GridQueryState>
  initialVisual?: Partial<GridVisualState>
}): GridInternalState {
  const {
    resolvedDefinition, definitionKey, resolvedPreferences, preferencesKey, hasPreferencesEvent,
    initialQuery, initialVisual,
  } = inputs
  const definitionChanged =
    resolvedDefinition !== null && previous.definitionKey !== definitionKey
  const preferencesEventChanged =
    resolvedDefinition !== null
    && hasPreferencesEvent
    && preferencesKey !== null
    && previous.preferencesKey !== preferencesKey

  if (resolvedDefinition && (definitionChanged || preferencesEventChanged)) {
    const reconciled = resolvedPreferences
      ? reconcilePreferences(resolvedPreferences, resolvedDefinition)
      : null
    let nextQuery = previous.query
    let nextVisual = previous.visual

    if (definitionChanged) {
      nextQuery = createDefaultQueryState(resolvedDefinition, reconciled, initialQuery)
      nextVisual = createDefaultVisualState(resolvedDefinition, reconciled, initialVisual)
    } else if (preferencesEventChanged) {
      if (reconciled) {
        const current = preferencesFromState(
          previous.visual,
          previous.query,
          resolvedDefinition,
        )
        if (!arePreferencesEqual(current, reconciled)) {
          nextQuery = {
            ...previous.query,
            page: 1,
            pageSize: reconciled.pageSize,
            sorting: copySorting(reconciled.sorting),
          }
          nextVisual = createDefaultVisualState(resolvedDefinition, reconciled)
        }
      } else {
        nextQuery = createDefaultQueryState(resolvedDefinition, null, initialQuery)
        nextVisual = createDefaultVisualState(resolvedDefinition, null, initialVisual)
      }
    }

    return {
      ...previous,
      query: nextQuery,
      visual: nextVisual,
      definitionKey,
      preferencesKey: hasPreferencesEvent
        ? preferencesKey
        : definitionChanged
          ? null
          : previous.preferencesKey,
    }
  }
  return previous
}

// The page is intentionally excluded: explicit identities survive paging, not changed criteria.
export function selectionScopeKey(
  tableKey: string | undefined,
  definitionKey: string | null,
  rowIdKey: string,
  remoteMode: boolean,
  enabled: boolean,
  query: GridQueryState,
): string {
  return JSON.stringify([tableKey, definitionKey, rowIdKey, remoteMode, enabled,
    query.search, query.filters, query.filterGroup ?? null, query.groupBy, query.sorting, query.pageSize])
}

export function setQuerySorting(previous: GridQueryState, sorting: GridSortEntry[]): GridQueryState {
  const nextSorting = previous.groupBy.length > 0
    ? sorting.filter((entry) => previous.groupBy.includes(entry.id))
    : sorting
  return { ...previous, page: 1, sorting: copySorting(nextSorting) }
}

export function toggleQuerySort(
  previous: GridQueryState,
  columnKey: string,
  options?: ToggleSortOptions,
): GridQueryState {
  if (previous.groupBy.length > 0 && !previous.groupBy.includes(columnKey)) {
    return previous
  }
  return { ...previous, page: 1, sorting: toggleSortEntry(previous.sorting, columnKey, options) }
}

export function clearQueryFilters(previous: GridQueryState): GridQueryState {
  return {
    ...previous,
    page: 1,
    filters: clearFilters(),
    ...(previous.filterGroup ? { filterGroup: null } : {}),
  }
}

export function resolveQueryGroupBy(columnKeys: string[], definition: GridDefinition | null): string[] | null {
  const normalized = normalizeGroupBy(columnKeys)
  if (normalized.length > 0 && definition) {
    const known = new Set(definition.columns.map((column) => column.key.toLowerCase()))
    if (normalized.some((key) => !known.has(key.toLowerCase()))) {
      return null
    }
  }
  return normalized
}

function applyViewQuery(
  previous: GridQueryState,
  configuration: GridViewConfiguration,
  resolvedDefinition: GridDefinition | null,
): GridQueryState {
  const next = { ...previous }
  let resetsPage = false
  if (configuration.filters !== undefined && configuration.filters !== null) {
    next.filters = copyFilters(configuration.filters)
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
    next.sorting = copySorting(configuration.sorting)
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
}

function applyViewVisual(
  previous: GridVisualState,
  configuration: GridViewConfiguration,
  resolvedDefinition: GridDefinition | null,
): GridVisualState {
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
}

export function applyGridView(
  previous: GridInternalState,
  configuration: GridViewConfiguration,
  definition: GridDefinition | null,
): GridInternalState {
  const hasQueryOverrides =
    configuration.filters !== undefined
    || configuration.filterGroup !== undefined
    || configuration.search !== undefined
    || configuration.sorting !== undefined
    || configuration.groupBy !== undefined
    || configuration.pageSize !== undefined
    || configuration.density !== undefined
    || configuration.columns !== undefined

  const hasVisualOverrides = configuration.columns !== undefined || configuration.density !== undefined
  if (!hasQueryOverrides && !hasVisualOverrides) return previous
  return {
    ...previous,
    query: hasQueryOverrides ? applyViewQuery(previous.query, configuration, definition) : previous.query,
    visual: hasVisualOverrides ? applyViewVisual(previous.visual, configuration, definition) : previous.visual,
  }
}
