import type { GridColumnMetadata, GridColumnMetadataOption, GridRow } from '../types/grid'

export function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

export function asColumnMetadata(value: unknown): GridColumnMetadata {
  return isRecord(value) ? (value as GridColumnMetadata) : {}
}

export function getColumnMetadataOptions(metadata: unknown): GridColumnMetadataOption[] {
  const raw = asColumnMetadata(metadata).options
  if (!Array.isArray(raw)) {
    return []
  }

  return raw.filter(
    (option): option is GridColumnMetadataOption =>
      isRecord(option) && typeof option.value === 'string' && typeof option.label === 'string',
  )
}

export function getStatusVariants(metadata: unknown): Record<string, string> {
  const raw = asColumnMetadata(metadata).variants
  if (!isRecord(raw)) {
    return {}
  }

  return Object.fromEntries(
    Object.entries(raw).filter((entry): entry is [string, string] => typeof entry[1] === 'string'),
  )
}

export function getCellValue<TData extends GridRow = GridRow>(
  row: TData,
  key: string,
): unknown {
  if (key in row) {
    return row[key]
  }

  const lowerKey = key.toLowerCase()
  for (const [rowKey, value] of Object.entries(row)) {
    if (rowKey.toLowerCase() === lowerKey) {
      return value
    }
  }

  return undefined
}
