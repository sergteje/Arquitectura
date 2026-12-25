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
      className={cn('flex flex-wrap items-center gap-2', className)}
      role="region"
      aria-label="Filters"
    >
      {showActive &&
        grid.query.filters.map((filter) => {
          const column = grid.columns.find((candidate) => candidate.key === filter.id)
          const label = column?.title ?? filter.id
          const formattedValue = formatFilterValue(column, filter.operator, filter.value)
          return (
            <span
              key={filter.id}
              className="inline-flex items-center gap-1 rounded-full border border-primary/25 bg-primary/5 px-2.5 py-1 text-xs"
            >
              {showEditor ? <button type="button" className="font-medium underline-offset-2 hover:underline focus-visible:ring-2 focus-visible:ring-ring"
                aria-label={`Edit filter ${label}`} onClick={() => { setEditingId(filter.id); setDraft({ ...filter }) }}>
                {label}: {filter.operator}{formattedValue !== '' ? ` ${formattedValue}` : ''}
              </button> : <span>{label}: {filter.operator}{formattedValue !== '' ? ` ${formattedValue}` : ''}</span>}
              <button
                type="button"
                aria-label={`Remove filter ${label}`}
                className="rounded-full p-0.5 hover:bg-muted focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                onClick={() => grid.removeFilter(filter.id)}
              >
                <X className="h-3 w-3" aria-hidden="true" />
              </button>
            </span>
          )
        })}

      {showActive && (grid.query.filters.length > 0 || group) && (
        <Button type="button" variant="ghost" size="sm" onClick={grid.clearFilters}>
          Clear filters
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
          <Plus className="mr-1 h-4 w-4" aria-hidden="true" />
          Add filter
        </Button>
      )}

      {showEditor && draft && draftColumn && (
        <form
          className="flex flex-wrap items-center gap-2 rounded-md border border-border bg-muted/30 p-2"
          onSubmit={(event) => {
            event.preventDefault()
            submit()
          }}
        >
          <DataGridFilterFields columns={filterableColumns} rule={draft} onChange={setDraft} />
          {exceedsGroupLimit && (
            <span className="text-sm text-muted-foreground">At most {maxFilterRules} rules are allowed.</span>
          )}
          <Button type="submit" size="sm" disabled={!draftValueResult.valid || exceedsGroupLimit}>
            Apply
          </Button>
          <Button type="button" variant="ghost" size="sm" onClick={() => { setDraft(null); setEditingId(null) }}>
            Cancel
          </Button>
        </form>
      )}
    </div>
  )
}
