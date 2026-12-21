import type { GridColumnDefinition } from '../../types/grid'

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

  if (Array.isArray(value)) {
    return value.map((item) => String(item)).join(', ')
  }

  if (typeof value === 'boolean') {
    return value ? 'true' : 'false'
  }

  if (column) {
    const options = (column.metadata as { options?: { value: string; label: string }[] } | null)?.options
    const option = options?.find((item) => item.value === String(value))
    if (option) {
      return option.label
    }
  }

  return String(value)
}
