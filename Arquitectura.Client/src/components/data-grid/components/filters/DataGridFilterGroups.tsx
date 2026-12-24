import { useState } from 'react'
import { Button } from '@/components/ui/button'
import type { GridColumnDefinition, GridFilterGroup } from '../../types/grid'
import { DataGridFilterFields, filterSelectClass } from './DataGridFilterFields'
import {
  filterGroupSize, maxFilterDepth, maxFilterGroups, maxFilterRules, newFilterRule, prepareFilterGroup,
} from './filterValues'

const emptyGroup = (): GridFilterGroup => ({ operator: 'and', filters: [], groups: [] })

interface FilterGroupEditorProps {
  group: GridFilterGroup
  columns: GridColumnDefinition[]
  depth: number
  label: string
  canAddRule: boolean
  canAddGroup: boolean
  onChange: (group: GridFilterGroup) => void
  onRemove?: () => void
}

function FilterGroupEditor({
  group, columns, depth, label, canAddRule, canAddGroup, onChange, onRemove,
}: FilterGroupEditorProps) {
  return (
    <fieldset className="min-w-0 space-y-2 rounded-md border border-border p-3">
      <legend className="px-1 text-sm font-medium">{label}</legend>
      <div className="flex flex-wrap items-center gap-2">
        <select
          aria-label="Group operator"
          className={filterSelectClass}
          value={group.operator}
          onChange={(event) => onChange({
            ...group,
            operator: event.target.value === 'or' ? 'or' : 'and',
          })}
        >
          <option value="and">Match all (AND)</option>
          <option value="or">Match any (OR)</option>
        </select>
        {onRemove && (
          <Button type="button" variant="ghost" size="sm" onClick={onRemove}>
            Remove subgroup
          </Button>
        )}
      </div>
      {group.filters.map((rule, index) => (
        <div key={index} className="flex flex-wrap items-center gap-2">
          <DataGridFilterFields
            columns={columns}
            rule={rule}
            onChange={(next) => onChange({
              ...group, filters: group.filters.map((entry, i) => i === index ? next : entry),
            })}
          />
          <Button
            type="button"
            variant="ghost"
            size="sm"
            aria-label={`Remove rule ${index + 1}`}
            onClick={() => onChange({ ...group, filters: group.filters.filter((_, i) => i !== index) })}
          >
            Remove
          </Button>
        </div>
      ))}
      {group.groups.map((child, index) => (
        <FilterGroupEditor
          key={index}
          group={child}
          columns={columns}
          depth={depth + 1}
          label={`Subgroup ${index + 1}`}
          canAddRule={canAddRule}
          canAddGroup={canAddGroup}
          onChange={(next) => onChange({
            ...group, groups: group.groups.map((entry, i) => i === index ? next : entry),
          })}
          onRemove={() => onChange({ ...group, groups: group.groups.filter((_, i) => i !== index) })}
        />
      ))}
      <div className="flex flex-wrap gap-2">
        <Button
          type="button"
          size="sm"
          variant="outline"
          disabled={!canAddRule || !columns.length}
          onClick={() => onChange({ ...group, filters: [...group.filters, newFilterRule(columns[0])] })}
        >
          Add rule
        </Button>
        <Button
          type="button"
          size="sm"
          variant="outline"
          disabled={!canAddGroup || depth >= maxFilterDepth}
          onClick={() => onChange({ ...group, groups: [...group.groups, emptyGroup()] })}
        >
          Add subgroup
        </Button>
      </div>
    </fieldset>
  )
}

interface FilterGroupsProps {
  columns: GridColumnDefinition[]
  group: GridFilterGroup | null
  flatCount: number
  onChange: (group: GridFilterGroup | null) => void
  showActive: boolean
  showEditor: boolean
}

export function DataGridFilterGroups({
  columns, group, flatCount, onChange, showActive, showEditor,
}: FilterGroupsProps) {
  const [draft, setDraft] = useState<GridFilterGroup | null>(null)

  if (!draft || !showEditor) {
    return (
      <>
        {showActive && group && (
          <span className="rounded-full border border-border bg-muted/60 px-2.5 py-1 text-xs">
            {group.operator.toUpperCase()} filter group · {filterGroupSize(group).rules} rules
          </span>
        )}
        {showEditor && (group || (columns.length > 0 && flatCount < maxFilterRules)) && (
          <Button type="button" size="sm" variant="outline" onClick={() => setDraft(group ?? emptyGroup())}>
            {group ? 'Edit filter group' : 'Add filter group'}
          </Button>
        )}
        {showActive && group && (
          <Button type="button" size="sm" variant="ghost" onClick={() => onChange(null)}>
            Remove filter group
          </Button>
        )}
      </>
    )
  }

  const size = filterGroupSize(draft)
  const ruleCount = size.rules + flatCount
  const prepared = ruleCount <= maxFilterRules ? prepareFilterGroup(draft, columns) : null
  return (
    <form
      className="w-full space-y-2"
      onSubmit={(event) => {
        event.preventDefault()
        if (prepared) {
          onChange(prepared)
          setDraft(null)
        }
      }}
    >
      <p className="text-sm text-muted-foreground">
        Each group needs at least one rule or subgroup. Limit: {maxFilterRules} rules and {maxFilterDepth} levels.
      </p>
      <FilterGroupEditor
        group={draft}
        columns={columns}
        depth={1}
        label="Filter group"
        canAddRule={ruleCount < maxFilterRules}
        canAddGroup={size.groups < maxFilterGroups && ruleCount < maxFilterRules}
        onChange={setDraft}
      />
      <div className="flex gap-2">
        <Button type="submit" size="sm" disabled={!prepared}>Apply filter group</Button>
        <Button type="button" size="sm" variant="ghost" onClick={() => setDraft(null)}>Cancel</Button>
      </div>
    </form>
  )
}
