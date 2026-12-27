import { useUiLocale, t } from '@/lib/uiText'
import { getColumnMetadataOptions } from '../../utils/values'
import type { GridColumnDefinition } from '../../types/grid'
import { isValuelessOperator } from './filterValues'

export interface DataGridFilterValueInputProps {
  column: GridColumnDefinition
  operator: string
  value: unknown
  onChange: (value: unknown) => void
}

const selectClass =
  'h-9 max-w-full rounded-md border border-input bg-card px-2 text-sm shadow-sm focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background'
const inputClass =
  'h-9 max-w-full rounded-md border border-input bg-card px-3 text-sm shadow-sm focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background'

function inputType(column: GridColumnDefinition): string {
  const dataType = column.dataType.toLowerCase()
  if (['integer', 'decimal', 'number', 'currency', 'percentage'].includes(dataType)) {
    return 'number'
  }
  if (dataType === 'date') return 'date'
  if (dataType === 'datetime') return 'datetime-local'
  return 'text'
}

function selectOptions(column: GridColumnDefinition): { value: string; label: string }[] {
  const dataType = column.dataType.toLowerCase()
  if (dataType === 'boolean') {
    return [
      { value: 'true', label: t('common.true') },
      { value: 'false', label: t('common.false') },
    ]
  }

  if (dataType === 'enum' || dataType === 'status' || column.filterType === 'select') {
    return getColumnMetadataOptions(column.metadata)
  }

  return []
}

export function DataGridFilterValueInput({
  column,
  operator,
  value,
  onChange,
}: DataGridFilterValueInputProps) {
  useUiLocale()
  if (isValuelessOperator(operator)) {
    return null
  }

  const normalized = operator.toLowerCase()
  const type = inputType(column)
  const options = selectOptions(column)

  if (normalized === 'between') {
    const values = Array.isArray(value) ? value : ['', '']
    return (
      <div className="flex min-w-0 max-w-full flex-wrap items-center gap-1">
        <input
          type={type}
          aria-label={t('grid.from', { column: column.title })}
          className={`${inputClass} w-28`}
          value={String(values[0] ?? '')}
          onChange={(event) => onChange([event.target.value, String(values[1] ?? '')])}
        />
        <span className="text-muted-foreground">–</span>
        <input
          type={type}
          aria-label={t('grid.to', { column: column.title })}
          className={`${inputClass} w-28`}
          value={String(values[1] ?? '')}
          onChange={(event) => onChange([String(values[0] ?? ''), event.target.value])}
        />
      </div>
    )
  }

  if (normalized === 'in' || normalized === 'notin') {
    return (
      <input
        type="text"
        aria-label={t('grid.filterValue')}
        placeholder={t('grid.commaSeparated')}
        className={`${inputClass} w-48`}
        value={typeof value === 'string' ? value : ''}
        onChange={(event) => onChange(event.target.value)}
      />
    )
  }

  if (options.length > 0) {
    return (
      <select
        aria-label={t('grid.filterValue')}
        className={selectClass}
        value={typeof value === 'string' ? value : ''}
        onChange={(event) => onChange(event.target.value)}
      >
        <option value="">{t('common.select')}</option>
        {options.map((option) => (
          <option key={option.value} value={option.value}>
            {option.label}
          </option>
        ))}
      </select>
    )
  }

  return (
    <input
      type={type}
      aria-label={t('grid.filterValue')}
      className={`${inputClass} w-40`}
      value={typeof value === 'string' ? value : ''}
      onChange={(event) => onChange(event.target.value)}
    />
  )
}
