import { t, uiLocale } from '@/lib/uiText'
import type { GridColumnDefinition } from '../types/grid'
import { getColumnMetadataOptions, getStatusVariants } from './values'

function toFiniteNumber(value: unknown): number | null {
  if (typeof value === 'number' && Number.isFinite(value)) {
    return value
  }

  if (typeof value === 'string' && value.trim() !== '') {
    const parsed = Number(value)
    return Number.isFinite(parsed) ? parsed : null
  }

  return null
}

function toDate(value: unknown): Date | null {
  if (value instanceof Date) {
    return Number.isNaN(value.getTime()) ? null : value
  }

  if (typeof value === 'string' || typeof value === 'number') {
    const parsed = new Date(value)
    return Number.isNaN(parsed.getTime()) ? null : parsed
  }

  return null
}

export function formatTextValue(value: unknown): string {
  if (value === null || value === undefined) {
    return ''
  }

  if (typeof value === 'object') {
    try {
      return JSON.stringify(value)
    } catch {
      return String(value)
    }
  }

  return String(value)
}

export function formatNumberValue(value: unknown, locale: string = uiLocale): string {
  const number = toFiniteNumber(value)
  if (number === null) {
    return formatTextValue(value)
  }

  return new Intl.NumberFormat(locale).format(number)
}

export function formatCurrencyValue(value: unknown, currency = 'USD', locale: string = uiLocale): string {
  const number = toFiniteNumber(value)
  if (number === null) {
    return formatTextValue(value)
  }

  try {
    return new Intl.NumberFormat(locale, { style: 'currency', currency }).format(number)
  } catch {
    return formatNumberValue(number, locale)
  }
}

export function formatDateValue(value: unknown, locale: string = uiLocale): string {
  const date = toDate(value)
  if (!date) {
    return formatTextValue(value)
  }

  return new Intl.DateTimeFormat(locale, { dateStyle: 'medium' }).format(date)
}

export function formatDateTimeValue(value: unknown, locale: string = uiLocale): string {
  const date = toDate(value)
  if (!date) {
    return formatTextValue(value)
  }

  return new Intl.DateTimeFormat(locale, { dateStyle: 'medium', timeStyle: 'short' }).format(date)
}

export function formatBooleanValue(value: unknown): string {
  if (typeof value === 'boolean') {
    return value ? t('common.yes') : t('common.no')
  }

  if (typeof value === 'string') {
    const normalized = value.trim().toLowerCase()
    if (normalized === 'true') return t('common.yes')
    if (normalized === 'false') return t('common.no')
  }

  return formatTextValue(value)
}

export function resolveEnumLabel(column: GridColumnDefinition, value: unknown): string {
  const text = formatTextValue(value)
  if (text === '') {
    return ''
  }

  const option = getColumnMetadataOptions(column.metadata).find(
    (item) => item.value === text || item.value === String(value),
  )

  return option?.label ?? text
}

export function resolveStatusVariant(column: GridColumnDefinition, value: unknown): string {
  const key = formatTextValue(value)
  const variants = getStatusVariants(column.metadata)
  return variants[key] ?? 'secondary'
}
