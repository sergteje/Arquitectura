import { useState } from 'react'
import { Plus, X } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'
import { DataGridFilterValueInput } from './DataGridFilterValueInput'
import { buildFilterValue, formatFilterValue } from './filterValues'

export interface DataGridFiltersProps {
  className?: string
  showActive?: boolean
  showEditor?: boolean
}

interface FilterDraft {
  columnKey: string
  operator: string
  value: unknown
}

const selectClass =
  'h-9 rounded-md border border-input bg-transparent px-2 text-sm shadow-sm focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring'

export function DataGridFilters({
  className,
  showActive = true,
  showEditor = true,
}: DataGridFiltersProps) {
  const grid = useDataGridContext()
  const [draft, setDraft] = useState<FilterDraft | null>(null)
  const filterableColumns = grid.columns.filter((column) => column.filterable)

  if (filterableColumns.length === 0 && grid.query.filters.length === 0) {
    return null
  }

  const draftColumn = draft
    ? filterableColumns.find((column) => column.key === draft.columnKey)
    : undefined
  const draftValueResult =
    draft && draftColumn
      ? buildFilterValue(draftColumn, draft.operator, draft.value)
      : { valid: false }

  const openEditor = () => {
    const first = filterableColumns[0]
    if (!first) return
    setDraft({
      columnKey: first.key,
      operator: first.allowedOperators[0] ?? 'equals',
      value: undefined,
    })
  }

  const submit = () => {
    if (!draft || !draftColumn || !draftValueResult.valid) return
    grid.addFilter({
      id: draftColumn.key,
      operator: draft.operator,
      ...(draftValueResult.value !== undefined ? { value: draftValueResult.value } : {}),
    })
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
              className="inline-flex items-center gap-1 rounded-full border border-border bg-muted/60 px-2.5 py-1 text-xs"
            >
              <span>
                {label}: {filter.operator}
                {formattedValue !== '' ? ` ${formattedValue}` : ''}
              </span>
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

      {showActive && grid.query.filters.length > 0 && (
        <Button type="button" variant="ghost" size="sm" onClick={grid.clearFilters}>
          Clear filters
        </Button>
      )}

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
          <select
            aria-label="Filter column"
            className={selectClass}
            value={draft.columnKey}
            onChange={(event) => {
              const nextColumn = filterableColumns.find(
                (column) => column.key === event.target.value,
              )
              if (!nextColumn) return
              setDraft({
                columnKey: nextColumn.key,
                operator: nextColumn.allowedOperators[0] ?? 'equals',
                value: undefined,
              })
            }}
          >
            {filterableColumns.map((column) => (
              <option key={column.key} value={column.key}>
                {column.title}
              </option>
            ))}
          </select>

          <select
            aria-label="Filter operator"
            className={selectClass}
            value={draft.operator}
            onChange={(event) =>
              setDraft({ ...draft, operator: event.target.value, value: undefined })
            }
          >
            {draftColumn.allowedOperators.map((operator) => (
              <option key={operator} value={operator}>
                {operator}
              </option>
            ))}
          </select>

          <DataGridFilterValueInput
            column={draftColumn}
            operator={draft.operator}
            value={draft.value}
            onChange={(value) => setDraft({ ...draft, value })}
          />

          <Button type="submit" size="sm" disabled={!draftValueResult.valid}>
            Apply
          </Button>
          <Button type="button" variant="ghost" size="sm" onClick={() => setDraft(null)}>
            Cancel
          </Button>
        </form>
      )}
    </div>
  )
}
