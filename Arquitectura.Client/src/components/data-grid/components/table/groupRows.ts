import type {
  GridColumnDefinition,
  GridFilterEntry,
  GridFilterGroup,
  GridQueryRequest,
  GridRow,
} from '../../types/grid'

export const MAX_GROUP_DETAIL_ROWS = 500

export function getGroupLevel(row: GridRow): number {
  if (typeof row.__level === 'number') return row.__level
  if (typeof row.__level === 'string' && row.__level.trim() !== '') {
    const parsed = Number(row.__level)
    if (Number.isInteger(parsed) && parsed >= 0) return parsed
  }
  return 0
}

export function getGroupRowValues(row: GridRow, groupBy: string[]): unknown[] {
  const level = getGroupLevel(row)
  return groupBy.slice(0, level + 1).map((key) => row[key] ?? null)
}

export function getGroupRowKey(row: GridRow, groupBy: string[]): string {
  return JSON.stringify(getGroupRowValues(row, groupBy))
}

export function filterVisibleGroupRows(
  rows: GridRow[],
  groupBy: string[],
  collapsed: Set<string>,
): GridRow[] {
  if (groupBy.length <= 1) return rows

  const visible: GridRow[] = []
  let hideBelowLevel: number | null = null
  for (const row of rows) {
    const level = getGroupLevel(row)
    if (hideBelowLevel !== null) {
      if (level > hideBelowLevel) continue
      hideBelowLevel = null
    }

    visible.push(row)
    if (row.__count !== undefined && collapsed.has(getGroupRowKey(row, groupBy))) {
      hideBelowLevel = level
    }
  }

  return visible
}

export function expandableGroupKeys(rows: GridRow[], groupBy: string[]): Set<string> {
  const keys = new Set<string>()
  if (groupBy.length <= 1) return keys

  for (let index = 0; index < rows.length - 1; index += 1) {
    const row = rows[index]
    if (row.__count === undefined) continue
    if (getGroupLevel(rows[index + 1]) > getGroupLevel(row)) {
      keys.add(getGroupRowKey(row, groupBy))
    }
  }

  return keys
}

function toDayString(value: unknown): string | null {
  if (typeof value === 'string') {
    const match = /^(\d{4}-\d{2}-\d{2})/.exec(value)
    if (match) return match[1]
  }
  if (value instanceof Date && !Number.isNaN(value.getTime())) {
    return value.toISOString().slice(0, 10)
  }
  return null
}

export function buildGroupDetailFilters(
  columns: readonly GridColumnDefinition[],
  groupBy: string[],
  row: GridRow,
): GridFilterEntry[] {
  const level = getGroupLevel(row)
  const filters: GridFilterEntry[] = []
  for (let index = 0; index <= level; index += 1) {
    const key = groupBy[index]
    if (!key) continue
    const value = row[key] ?? null
    const column = columns.find((candidate) => candidate.key === key)
    const dataType = column?.dataType.toLowerCase() ?? ''
    const isDate = dataType === 'date' || dataType === 'datetime'
    if (isDate) {
      const day = toDayString(value)
      const supportsBetween = column?.allowedOperators.some(
        (operator) => operator.toLowerCase() === 'between',
      )
      if (day && supportsBetween) {
        filters.push({
          id: key,
          operator: 'between',
          value: [`${day}T00:00:00`, `${day}T23:59:59.9999999`],
        })
        continue
      }
      if (day) {
        filters.push({ id: key, operator: 'equals', value: `${day}T00:00:00` })
        continue
      }
    }
    if (value === null || value === '') {
      const supportsIsEmpty = column?.allowedOperators.some(
        (operator) => operator.toLowerCase() === 'isempty',
      )
      if (supportsIsEmpty) {
        filters.push({ id: key, operator: 'isempty' })
        continue
      }
    }
    filters.push({ id: key, operator: 'equals', value })
  }
  return filters
}

function copyFilterGroup(group: GridFilterGroup): GridFilterGroup {
  return {
    operator: group.operator,
    filters: group.filters.map((entry) => ({
      ...entry,
      ...(Array.isArray(entry.value) ? { value: [...entry.value] } : {}),
    })),
    groups: group.groups.map(copyFilterGroup),
  }
}

export function buildGroupDetailRequest(
  request: GridQueryRequest,
  columns: readonly GridColumnDefinition[],
  groupBy: string[],
  row: GridRow,
  pageSize: number,
): GridQueryRequest {
  return {
    page: 1,
    pageSize,
    search: request.search,
    sorting: request.sorting.map((entry) => ({ ...entry })),
    filters: [
      ...request.filters.map((entry) => ({
        ...entry,
        ...(Array.isArray(entry.value) ? { value: [...entry.value] } : {}),
      })),
      ...buildGroupDetailFilters(columns, groupBy, row),
    ],
    ...(request.filterGroup ? { filterGroup: copyFilterGroup(request.filterGroup) } : {}),
    groupBy: null,
  }
}
