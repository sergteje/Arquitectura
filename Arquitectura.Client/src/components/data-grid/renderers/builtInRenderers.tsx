import { useUiLocale } from '@/lib/uiText'
import type { GridRendererProps } from './types'
import {
  formatBooleanValue,
  formatCurrencyValue,
  formatDateValue,
  formatDateTimeValue,
  formatNumberValue,
  formatTextValue,
  resolveEnumLabel,
  resolveStatusVariant,
} from '../utils/format'

const statusVariantClasses: Record<string, string> = {
  success: 'bg-success-muted text-success',
  secondary: 'bg-muted text-muted-foreground',
  warning: 'bg-warning-muted text-warning',
  destructive: 'bg-destructive-muted text-destructive',
  info: 'bg-info-muted text-info',
}

function statusClass(variant: string): string {
  return statusVariantClasses[variant] ?? statusVariantClasses.secondary
}

export function TextRenderer({ value }: GridRendererProps) {
  return <span>{formatTextValue(value)}</span>
}

export function NumberRenderer({ value }: GridRendererProps) {
  useUiLocale()
  return <span className="tabular-nums">{formatNumberValue(value)}</span>
}

export function CurrencyRenderer({ value, column }: GridRendererProps) {
  useUiLocale()
  return <span className="tabular-nums">{formatCurrencyValue(value, column.format ?? 'USD')}</span>
}

export function DateRenderer({ value }: GridRendererProps) {
  useUiLocale()
  return <span>{formatDateValue(value)}</span>
}

export function DateTimeRenderer({ value }: GridRendererProps) {
  useUiLocale()
  return <span>{formatDateTimeValue(value)}</span>
}

export function BooleanRenderer({ value }: GridRendererProps) {
  useUiLocale()
  return <span>{formatBooleanValue(value)}</span>
}

export function StatusRenderer({ value, column }: GridRendererProps) {
  useUiLocale()
  const variant = resolveStatusVariant(column, value)
  const label = resolveEnumLabel(column, value)
  return (
    <span
      data-status-variant={variant}
      className={`inline-flex items-center rounded-full px-2 py-0.5 text-xs font-medium ${statusClass(variant)}`}
    >
      {label}
    </span>
  )
}

export function EnumRenderer({ value, column }: GridRendererProps) {
  useUiLocale()
  return <span>{resolveEnumLabel(column, value)}</span>
}
