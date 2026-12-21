import type { GridQueryState, GridVisualState } from '../core/state'
import type {
  GridColumnDefinition,
  GridColumnPreference,
  GridDefinition,
  GridDensity,
  GridPreferences,
  GridSortEntry,
} from '../types/grid'
import { clampPageSize } from '../core/state'

const validDensities: GridDensity[] = ['comfortable', 'compact', 'spacious']

function clampColumnWidth(
  column: GridColumnDefinition,
  width: number | null | undefined,
): number | null {
  const candidate = width ?? column.width
  if (candidate === null || candidate === undefined || !Number.isFinite(candidate)) {
    return null
  }

  const minimum = column.minWidth ?? Number.NEGATIVE_INFINITY
  const maximum = column.maxWidth ?? Number.POSITIVE_INFINITY
  return Math.min(Math.max(Math.round(candidate), minimum), maximum)
}

function normalizeColumn(
  column: GridColumnDefinition,
  preference: GridColumnPreference | undefined,
  order: number,
): GridColumnPreference {
  return {
    key: column.key,
    visible: column.alwaysVisible
      ? true
      : preference?.visible ?? column.defaultVisible,
    order,
    width: clampColumnWidth(column, preference?.width),
    pinned: preference?.pinned === 'left' || preference?.pinned === 'right'
      ? preference.pinned
      : null,
  }
}

export function createDefaultPreferences(definition: GridDefinition): GridPreferences {
  const columns = [...definition.columns]
    .sort((left, right) => left.order - right.order)
    .map((column, index) => normalizeColumn(column, undefined, index))

  return {
    columns,
    sorting: [],
    density: definition.defaultDensity,
    pageSize: clampPageSize(definition.defaultPageSize, definition),
  }
}

export function reconcilePreferences(
  preferences: GridPreferences | null | undefined,
  definition: GridDefinition,
): GridPreferences {
  if (!preferences) {
    return createDefaultPreferences(definition)
  }

  const definitionColumns = [...definition.columns].sort(
    (left, right) => left.order - right.order,
  )
  const knownColumns = new Map(definitionColumns.map((column) => [column.key, column]))
  const sourceColumns = Array.isArray(preferences.columns) ? preferences.columns : []
  const seen = new Set<string>()

  const orderedSource = [...sourceColumns]
    .filter((preference) => preference && knownColumns.has(preference.key))
    .sort((left, right) => left.order - right.order)

  const columns: GridColumnPreference[] = []
  for (const preference of orderedSource) {
    if (seen.has(preference.key)) {
      continue
    }
    const column = knownColumns.get(preference.key)
    if (!column) {
      continue
    }
    seen.add(preference.key)
    columns.push(normalizeColumn(column, preference, columns.length))
  }

  for (const column of definitionColumns) {
    if (seen.has(column.key)) {
      continue
    }
    seen.add(column.key)
    columns.push(normalizeColumn(column, undefined, columns.length))
  }

  const sortableColumns = new Set(
    definitionColumns.filter((column) => column.sortable).map((column) => column.key),
  )
  const seenSorts = new Set<string>()
  const sorting: GridSortEntry[] = []
  for (const entry of Array.isArray(preferences.sorting) ? preferences.sorting : []) {
    if (!entry || !sortableColumns.has(entry.id) || seenSorts.has(entry.id)) {
      continue
    }
    seenSorts.add(entry.id)
    sorting.push({ id: entry.id, desc: Boolean(entry.desc) })
  }

  const density = validDensities.includes(preferences.density)
    ? preferences.density
    : definition.defaultDensity

  return {
    columns,
    sorting,
    density,
    pageSize: clampPageSize(preferences.pageSize ?? definition.defaultPageSize, definition),
  }
}

export function preferencesFromState(
  visual: GridVisualState,
  query: Pick<GridQueryState, 'sorting' | 'pageSize'>,
  definition?: GridDefinition | null,
): GridPreferences {
  const definitionColumns = definition
    ? [...definition.columns].sort((left, right) => left.order - right.order)
    : []
  const knownColumns = new Map(definitionColumns.map((column) => [column.key, column]))
  const orderedKeys = visual.columnOrder.filter(
    (key) => knownColumns.size === 0 || knownColumns.has(key),
  )
  for (const column of definitionColumns) {
    if (!orderedKeys.includes(column.key)) {
      orderedKeys.push(column.key)
    }
  }

  const columns: GridColumnPreference[] = orderedKeys.map((key, index) => {
    const column = knownColumns.get(key)
    const pinned = visual.columnPinning.left.includes(key)
      ? 'left'
      : visual.columnPinning.right.includes(key)
        ? 'right'
        : null
    return {
      key,
      visible: column?.alwaysVisible
        ? true
        : visual.columnVisibility[key] ?? column?.defaultVisible ?? true,
      order: index,
      width: column
        ? clampColumnWidth(column, visual.columnSizing[key])
        : visual.columnSizing[key] ?? null,
      pinned,
    }
  })

  return {
    columns,
    sorting: query.sorting.map((entry) => ({ id: entry.id, desc: entry.desc })),
    density: visual.density,
    pageSize: query.pageSize,
  }
}

export function arePreferencesEqual(
  left: GridPreferences | null | undefined,
  right: GridPreferences | null | undefined,
): boolean {
  if (!left || !right) {
    return left === right
  }

  return JSON.stringify(left) === JSON.stringify(right)
}
