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
  'h-9 rounded-md border border-input bg-transparent px-2 text-sm shadow-sm focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring'
const inputClass =
  'h-9 rounded-md border border-input bg-transparent px-3 text-sm shadow-sm focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring'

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
      { value: 'true', label: 'True' },
      { value: 'false', label: 'False' },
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
  if (isValuelessOperator(operator)) {
    return null
  }

  const normalized = operator.toLowerCase()
  const type = inputType(column)
  const options = selectOptions(column)

  if (normalized === 'between') {
    const values = Array.isArray(value) ? value : ['', '']
    return (
      <div className="flex items-center gap-1">
        <input
          type={type}
          aria-label={`From ${column.title}`}
          className={`${inputClass} w-28`}
          value={String(values[0] ?? '')}
          onChange={(event) => onChange([event.target.value, String(values[1] ?? '')])}
        />
        <span className="text-muted-foreground">–</span>
        <input
          type={type}
          aria-label={`To ${column.title}`}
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
        aria-label="Filter value"
        placeholder="Comma-separated values"
        className={`${inputClass} w-48`}
        value={typeof value === 'string' ? value : ''}
        onChange={(event) => onChange(event.target.value)}
      />
    )
  }

  if (options.length > 0) {
    return (
      <select
        aria-label="Filter value"
        className={selectClass}
        value={typeof value === 'string' ? value : ''}
        onChange={(event) => onChange(event.target.value)}
      >
        <option value="">Select...</option>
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
      aria-label="Filter value"
      className={`${inputClass} w-40`}
      value={typeof value === 'string' ? value : ''}
      onChange={(event) => onChange(event.target.value)}
    />
  )
}
