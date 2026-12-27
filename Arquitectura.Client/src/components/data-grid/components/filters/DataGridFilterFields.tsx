import { useUiLocale, t, operatorLabel } from '@/lib/uiText'
import type { GridColumnDefinition, GridFilterEntry } from '../../types/grid'
import { DataGridFilterValueInput } from './DataGridFilterValueInput'
import { newFilterRule } from './filterValues'

export const filterSelectClass =
  'h-9 max-w-full rounded-md border border-input bg-card px-2 text-sm focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background'

interface FilterFieldsProps {
  columns: GridColumnDefinition[]
  rule: GridFilterEntry
  onChange: (rule: GridFilterEntry) => void
}

export function DataGridFilterFields({ columns, rule, onChange }: FilterFieldsProps) {
  useUiLocale()
  const column = columns.find((candidate) => candidate.key === rule.id)
  const isList = ['in', 'notin'].includes(rule.operator.toLowerCase())
  const displayValue = Array.isArray(rule.value) && isList
    ? rule.value.join(', ')
    : typeof rule.value === 'number' || typeof rule.value === 'boolean'
      ? String(rule.value)
      : rule.value

  return (
    <>
      <select
        aria-label={t('grid.filterColumn')}
        className={filterSelectClass}
        value={column?.key ?? ''}
        onChange={(event) => {
          const next = columns.find((candidate) => candidate.key === event.target.value)
          if (next) onChange(newFilterRule(next))
        }}
      >
        {!column && <option value="">{t('grid.selectColumn')}</option>}
        {columns.map(({ key, title }) => <option key={key} value={key}>{title}</option>)}
      </select>
      {column && (
        <>
          <select
            aria-label={t('grid.filterOperator')}
            className={filterSelectClass}
            value={rule.operator}
            onChange={(event) => onChange({ id: rule.id, operator: event.target.value })}
          >
            {column.allowedOperators.map((operator) => (
              <option key={operator} value={operator}>{operatorLabel(operator)}</option>
            ))}
          </select>
          <DataGridFilterValueInput
            column={column}
            operator={rule.operator}
            value={displayValue}
            onChange={(value) => onChange({ ...rule, value })}
          />
        </>
      )}
    </>
  )
}
