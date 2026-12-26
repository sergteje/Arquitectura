import { formatBooleanValue, formatDateValue, formatNumberValue } from '../../utils/format'
import type { GridColumnDefinition, GridFilterEntry, GridFilterGroup } from '../../types/grid'

// Keep these in sync with DataTableLimits on the server.
export const maxFilterRules = 20
export const maxFilterGroups = 20
export const maxFilterDepth = 4
export const maxFilterArrayLength = 100
export const maxFilterValueBudget = 32_768

export function newFilterRule(column: GridColumnDefinition): GridFilterEntry {
  return { id: column.key, operator: column.allowedOperators[0] ?? 'equals' }
}

export function filterGroupSize(group: GridFilterGroup): { rules: number; groups: number } {
  let rules = group.filters.length
  let groups = 1
  for (const child of group.groups) {
    const size = filterGroupSize(child)
    rules += size.rules
    groups += size.groups
  }
  return { rules, groups }
}

export function prepareFilterGroup(
  draft: GridFilterGroup,
  columns: GridColumnDefinition[],
): GridFilterGroup | null {
  if (!draft.filters.length && !draft.groups.length) return null

  const filters: GridFilterEntry[] = []
  for (const rule of draft.filters) {
    const column = columns.find(({ key }) => key === rule.id)
    if (!column?.allowedOperators.includes(rule.operator)) return null

    const isList = ['in', 'notin'].includes(rule.operator.toLowerCase())
    // Keep an unchanged list from a saved view intact rather than parsing its display string.
    const result = isList && Array.isArray(rule.value)
      ? { valid: rule.value.length > 0, value: rule.value }
      : buildFilterValue(column, rule.operator, rule.value)
    if (!result.valid) return null
    filters.push({
      id: rule.id,
      operator: rule.operator,
      ...(result.value === undefined ? {} : { value: result.value }),
    })
  }

  const groups: GridFilterGroup[] = []
  for (const child of draft.groups) {
    const next = prepareFilterGroup(child, columns)
    if (!next) return null
    groups.push(next)
  }

  return { operator: draft.operator, filters, groups }
}

export const valuelessOperators = new Set([
  'isempty',
  'isnotempty',
  'istoday',
  'isthismonth',
  'istrue',
  'isfalse',
])

export function isValuelessOperator(operator: string): boolean {
  return valuelessOperators.has(operator.toLowerCase())
}

function isNumericType(dataType: string): boolean {
  return ['integer', 'decimal', 'number', 'currency', 'percentage'].includes(dataType.toLowerCase())
}

function isBooleanType(dataType: string): boolean {
  return dataType.toLowerCase() === 'boolean'
}

export function parseFilterScalar(column: GridColumnDefinition, raw: string): unknown {
  const trimmed = raw.trim()
  if (trimmed === '') {
    return undefined
  }

  if (isNumericType(column.dataType)) {
    const parsed = Number(trimmed)
    return Number.isFinite(parsed) ? parsed : undefined
  }

  if (isBooleanType(column.dataType)) {
    if (trimmed === 'true') return true
    if (trimmed === 'false') return false
    return undefined
  }

  return raw
}

export interface FilterValueResult {
  valid: boolean
  value?: unknown
}

export function buildFilterValue(
  column: GridColumnDefinition,
  operator: string,
  raw: unknown,
): FilterValueResult {
  if (isValuelessOperator(operator)) {
    return { valid: true }
  }

  const normalized = operator.toLowerCase()

  if (normalized === 'between') {
    const values = Array.isArray(raw) ? raw : ['', '']
    const start = parseFilterScalar(column, String(values[0] ?? ''))
    const end = parseFilterScalar(column, String(values[1] ?? ''))
    if (start === undefined || end === undefined) {
      return { valid: false }
    }
    return { valid: true, value: [start, end] }
  }

  if (normalized === 'in' || normalized === 'notin') {
    const text = typeof raw === 'string' ? raw : ''
    const parts = text
      .split(',')
      .map((part) => part.trim())
      .filter((part) => part !== '')
      .map((part) => parseFilterScalar(column, part))
      .filter((part) => part !== undefined)
    if (parts.length === 0) {
      return { valid: false }
    }
    return { valid: true, value: parts }
  }

  const parsed = parseFilterScalar(column, typeof raw === 'string' ? raw : String(raw ?? ''))
  if (parsed === undefined) {
    return { valid: false }
  }
  return { valid: true, value: parsed }
}

export function formatFilterValue(column: GridColumnDefinition | undefined, operator: string, value: unknown): string {
  if (isValuelessOperator(operator) || value === undefined || value === null) {
    return ''
  }

  const format = (item: unknown) => {
    if (typeof item === 'boolean') return formatBooleanValue(item)
    if (column) {
      const options = (column.metadata as { options?: { value: string; label: string }[] } | null)?.options
      const option = options?.find(({ value }) => value === String(item))
      if (option) return option.label
      if (column.dataType.toLowerCase() === 'date') return formatDateValue(item)
    }
    return typeof item === 'number' ? formatNumberValue(item) : String(item)
  }
  return Array.isArray(value) ? value.map(format).join('; ') : format(value)
}
