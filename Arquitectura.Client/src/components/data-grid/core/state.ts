import type {
  GridColumnPinning,
  GridColumnPreference,
  GridDefinition,
  GridDensity,
  GridFilterEntry,
  GridFilterGroup,
  GridPreferences,
  GridQueryRequest,
  GridRowSelectionState,
  GridSortEntry,
} from '../types/grid'

export interface GridQueryState {
  page: number
  pageSize: number
  search: string
  sorting: GridSortEntry[]
  filters: GridFilterEntry[]
  filterGroup?: GridFilterGroup | null
  groupBy: string[]
}

export interface GridVisualState {
  columnVisibility: Record<string, boolean>
  columnOrder: string[]
  columnSizing: Record<string, number>
  columnPinning: GridColumnPinning
  density: GridDensity
}

export interface GridSelectionState {
  rowSelection: GridRowSelectionState
}

export interface GridViewState {
  activeViewId: number | null
  activeViewName: string | null
}

export type GridSyncStatus = 'synced' | 'pending' | 'error'

export interface GridSyncState {
  status: GridSyncStatus
  error: string | null
}

export interface GridState {
  query: GridQueryState
  visual: GridVisualState
  selection: GridSelectionState
  view: GridViewState
  sync: GridSyncState
}

export function clampPageSize(pageSize: number, definition?: GridDefinition | null): number {
  const minimum = 1
  const maximum = definition?.maxPageSize ?? Number.MAX_SAFE_INTEGER
  return Math.min(Math.max(minimum, Math.trunc(pageSize)), maximum)
}

export function createDefaultQueryState(
  definition?: GridDefinition | null,
  preferences?: GridPreferences | null,
  initial?: Partial<GridQueryState>,
): GridQueryState {
  const pageSize = preferences?.pageSize ?? initial?.pageSize ?? definition?.defaultPageSize ?? 20
  const sorting = preferences ? preferences.sorting : initial?.sorting ?? []

  return {
    page: initial?.page ?? 1,
    pageSize: clampPageSize(pageSize, definition),
    search: initial?.search ?? '',
    sorting: copySorting(sorting),
    filters: copyFilters(initial?.filters ?? []),
    ...(initial?.filterGroup ? { filterGroup: copyFilterGroup(initial.filterGroup) } : {}),
    groupBy: normalizeGroupBy(initial?.groupBy),
  }
}

export function copyFilters(filters: readonly GridFilterEntry[]): GridFilterEntry[] {
  return filters.map((entry) => ({ ...entry }))
}

export function copySorting(sorting: readonly GridSortEntry[]): GridSortEntry[] {
  return sorting.map((entry) => ({ id: entry.id, desc: entry.desc }))
}

export function copyFilterGroup(group: GridFilterGroup): GridFilterGroup {
  return {
    operator: group.operator,
    filters: copyFilters(group.filters),
    groups: group.groups.map(copyFilterGroup),
  }
}

export function normalizeGroupBy(values?: readonly string[] | null): string[] {
  if (!values) return []
  const result: string[] = []
  const seen = new Set<string>()
  for (const raw of values) {
    const value = raw?.trim() ?? ''
    const key = value.toLowerCase()
    if (value === '' || seen.has(key)) continue
    seen.add(key)
    result.push(value)
  }
  return result
}

function preferenceMap(
  columns?: readonly GridColumnPreference[],
): Map<string, GridColumnPreference> {
  return new Map((columns ?? []).map((column) => [column.key, column]))
}

export function createDefaultVisualState(
  definition?: GridDefinition | null,
  preferences?: GridPreferences | null,
  initial?: Partial<GridVisualState>,
): GridVisualState {
  const preferencesByKey = preferenceMap(preferences?.columns)
  const columns = [...(definition?.columns ?? [])].sort((left, right) => left.order - right.order)
  const ordered = [...columns].sort((left, right) => {
    const leftPreference = preferencesByKey.get(left.key)
    const rightPreference = preferencesByKey.get(right.key)
    if (leftPreference && rightPreference) {
      return leftPreference.order - rightPreference.order
    }
    if (leftPreference) return -1
    if (rightPreference) return 1
    return left.order - right.order
  })

  const columnVisibility: Record<string, boolean> = {}
  const columnSizing: Record<string, number> = {}
  const pinnedLeft: string[] = []
  const pinnedRight: string[] = []

  for (const column of columns) {
    const preference = preferencesByKey.get(column.key)
    const visible = preference?.visible ?? column.defaultVisible
    columnVisibility[column.key] = column.alwaysVisible ? true : visible

    const width = preference?.width ?? column.width
    if (width !== null && width !== undefined) {
      columnSizing[column.key] = width
    }

    const pinned = preference?.pinned ?? null
    if (pinned === 'left' && column.pinnable) {
      pinnedLeft.push(column.key)
    } else if (pinned === 'right' && column.pinnable) {
      pinnedRight.push(column.key)
    }
  }

  const defaultOrder = ordered.map((column) => column.key)
  const columnOrder = initial?.columnOrder?.length ? [...initial.columnOrder] : defaultOrder

  return {
    columnVisibility: { ...columnVisibility, ...(initial?.columnVisibility ?? {}) },
    columnOrder,
    columnSizing: { ...columnSizing, ...(initial?.columnSizing ?? {}) },
    columnPinning: {
      left: initial?.columnPinning?.left ?? pinnedLeft,
      right: initial?.columnPinning?.right ?? pinnedRight,
    },
    density: initial?.density ?? preferences?.density ?? definition?.defaultDensity ?? 'comfortable',
  }
}

export function toGridQueryRequest(
  query: GridQueryState,
  searchOverride?: string,
): GridQueryRequest {
  const search = (searchOverride ?? query.search).trim()
  return {
    page: Math.max(1, query.page),
    pageSize: Math.max(1, query.pageSize),
    search: search === '' ? null : search,
    sorting: copySorting(query.sorting),
    filters: copyFilters(query.filters),
    ...(query.filterGroup ? { filterGroup: copyFilterGroup(query.filterGroup) } : {}),
    groupBy: query.groupBy.length > 0 ? [...query.groupBy] : null,
  }
}
