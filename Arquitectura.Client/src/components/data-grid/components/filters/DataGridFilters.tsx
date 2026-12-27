import { useUiLocale, t, operatorLabel } from '@/lib/uiText'
import { useState } from 'react'
import { Plus, X } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'
import type { GridFilterEntry } from '../../types/grid'
import { DataGridFilterFields } from './DataGridFilterFields'
import { DataGridFilterGroups } from './DataGridFilterGroups'
import { buildFilterValue, filterGroupSize, formatFilterValue, maxFilterRules, newFilterRule } from './filterValues'

export interface DataGridFiltersProps {
  className?: string
  showActive?: boolean
  showEditor?: boolean
}

export function DataGridFilters({
  className,
  showActive = true,
  showEditor = true,
}: DataGridFiltersProps) {
  useUiLocale()
  const grid = useDataGridContext()
  const [draft, setDraft] = useState<GridFilterEntry | null>(null)
  const [editingId, setEditingId] = useState<string | null>(null)
  const filterableColumns = grid.columns.filter((column) => column.filterable)
  const group = grid.query.filterGroup

  if (filterableColumns.length === 0 && grid.query.filters.length === 0 && !group) {
    return null
  }

  const draftColumn = draft
    ? filterableColumns.find((column) => column.key === draft.id)
    : undefined
  const draftValueResult =
    draft && draftColumn
      ? (['in', 'notin'].includes(draft.operator.toLowerCase()) && Array.isArray(draft.value)
          ? { valid: draft.value.length > 0, value: draft.value }
          : buildFilterValue(draftColumn, draft.operator, draft.value))
      : { valid: false }
  const exceedsGroupLimit = Boolean(group && draft
    && grid.query.filters.length + filterGroupSize(group).rules >= maxFilterRules
    && !editingId && !grid.query.filters.some((rule) => rule.id === draft.id))

  const openEditor = () => {
    const first = filterableColumns[0]
    if (!first) return
    setEditingId(null)
    setDraft(newFilterRule(first))
  }

  const submit = () => {
    if (!draft || !draftColumn || !draftValueResult.valid || exceedsGroupLimit) return
    const next = {
      id: draftColumn.key,
      operator: draft.operator,
      ...(draftValueResult.value !== undefined ? { value: draftValueResult.value } : {}),
    }
    if (editingId) {
      grid.setFilters([...grid.query.filters.filter((filter) => filter.id !== editingId && filter.id !== next.id), next])
    } else grid.addFilter(next)
    setEditingId(null)
    setDraft(null)
  }

  return (
    <div
      className={cn('flex min-w-0 flex-wrap items-center gap-2', className)}
      role="region"
      aria-label={t('grid.filters')}
    >
      {showActive &&
        grid.query.filters.map((filter) => {
          const column = grid.columns.find((candidate) => candidate.key === filter.id)
          const label = column?.title ?? filter.id
          const formattedValue = formatFilterValue(column, filter.operator, filter.value)
          return (
            <span
              key={filter.id}
              className="inline-flex min-w-0 max-w-full items-center gap-1 rounded-full border border-border bg-accent px-2 text-xs text-accent-foreground"
            >
              {showEditor ? <button type="button" className="min-h-6 min-w-0 wrap-anywhere rounded-full px-1 text-left font-medium underline-offset-2 hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                aria-label={t('grid.editFilter', { column: label })} onClick={() => { setEditingId(filter.id); setDraft({ ...filter }) }}>
                {label}: {operatorLabel(filter.operator)}{formattedValue !== '' ? ` ${formattedValue}` : ''}
              </button> : <span>{label}: {operatorLabel(filter.operator)}{formattedValue !== '' ? ` ${formattedValue}` : ''}</span>}
              <button
                type="button"
                aria-label={t('grid.removeFilter', { column: label })}
                className="inline-flex size-6 shrink-0 items-center justify-center rounded-full hover:bg-secondary focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                onClick={() => grid.removeFilter(filter.id)}
              >
                <X className="h-3 w-3" aria-hidden="true" />
              </button>
            </span>
          )
        })}

      {showActive && (grid.query.filters.length > 0 || group) && (
        <Button type="button" variant="ghost" size="sm" onClick={grid.clearFilters}>{t('grid.clearFilters')}
        </Button>
      )}

      <DataGridFilterGroups
        columns={filterableColumns}
        group={group ?? null}
        flatCount={grid.query.filters.length}
        onChange={grid.setFilterGroup}
        showActive={showActive}
        showEditor={showEditor}
      />

      {showEditor && !draft && (
        <Button
          type="button"
          variant="outline"
          size="sm"
          onClick={openEditor}
          disabled={filterableColumns.length === 0}
        >
          <Plus className="mr-1 h-4 w-4" aria-hidden="true" />{t('grid.addFilter')}
        </Button>
      )}

      {showEditor && draft && draftColumn && (
        <form
          className="flex min-w-0 max-w-full flex-wrap items-center gap-2 rounded-lg border border-border bg-card p-2"
          onSubmit={(event) => {
            event.preventDefault()
            submit()
          }}
        >
          <DataGridFilterFields columns={filterableColumns} rule={draft} onChange={setDraft} />
          {exceedsGroupLimit && (
            <span className="text-sm text-muted-foreground">{t('grid.maxRules', { max: maxFilterRules })}</span>
          )}
          <Button type="submit" size="sm" disabled={!draftValueResult.valid || exceedsGroupLimit}>{t('common.apply')}
          </Button>
          <Button type="button" variant="ghost" size="sm" onClick={() => { setDraft(null); setEditingId(null) }}>{t('common.cancel')}
          </Button>
        </form>
      )}
    </div>
  )
}
