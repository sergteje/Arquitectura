import type {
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

export function buildGroupDetailPath(groupBy: string[], row: GridRow) {
  const level = getGroupLevel(row)
  return groupBy.slice(0, level + 1).map((id) => ({
    id,
    value: row[id] ?? null,
  }))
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
    ],
    ...(request.filterGroup ? { filterGroup: copyFilterGroup(request.filterGroup) } : {}),
    groupBy: null,
    groupPath: buildGroupDetailPath(groupBy, row),
  }
}
