import { useUiLocale, t, operatorLabel } from '@/lib/uiText'
import { useState } from 'react'
import { X } from 'lucide-react'
import { Button } from '@/components/ui/button'
import type { GridColumnDefinition, GridFilterEntry, GridFilterGroup } from '../../types/grid'
import { DataGridFilterFields, filterSelectClass } from './DataGridFilterFields'
import {
  formatFilterValue, filterGroupSize, maxFilterDepth, maxFilterGroups, maxFilterRules, newFilterRule, prepareFilterGroup,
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
  useUiLocale()
  return (
    <fieldset className="min-w-0 max-w-full min-w-0 space-y-2 rounded-lg border border-border bg-card p-2 sm:p-3">
      <legend className="px-1 text-sm font-medium">{label}</legend>
      <div className="flex flex-wrap items-center gap-2">
        <select
          aria-label={t('grid.groupOperator')}
          className={filterSelectClass}
          value={group.operator}
          onChange={(event) => onChange({
            ...group,
            operator: event.target.value === 'or' ? 'or' : 'and',
          })}
        >
          <option value="and">{t('grid.matchAll')}</option>
          <option value="or">{t('grid.matchAny')}</option>
        </select>
        {onRemove && (
          <Button type="button" variant="ghost" size="sm" onClick={onRemove}>{t('grid.removeSubgroup')}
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
            aria-label={t('grid.removeRule', { n: index + 1 })}
            onClick={() => onChange({ ...group, filters: group.filters.filter((_, i) => i !== index) })}
          >{t('common.remove')}
          </Button>
        </div>
      ))}
      {group.groups.map((child, index) => (
        <FilterGroupEditor
          key={index}
          group={child}
          columns={columns}
          depth={depth + 1}
          label={t('grid.subgroup', { n: index + 1 })}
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
        >{t('grid.addRule')}
        </Button>
        <Button
          type="button"
          size="sm"
          variant="outline"
          disabled={!canAddGroup || depth >= maxFilterDepth}
          onClick={() => onChange({ ...group, groups: [...group.groups, emptyGroup()] })}
        >{t('grid.addSubgroup')}
        </Button>
      </div>
    </fieldset>
  )
}

type RuleAddress = { path: number[]; index: number }

function updateRule(group: GridFilterGroup, address: RuleAddress, replacement: GridFilterEntry | null): GridFilterGroup | null {
  const [child, ...rest] = address.path
  const next = child === undefined
    ? { ...group, filters: replacement
        ? group.filters.map((rule, index) => index === address.index ? replacement : rule)
        : group.filters.filter((_, index) => index !== address.index) }
    : { ...group, groups: group.groups.flatMap((entry, index) => {
        if (index !== child) return [entry]
        const updated = updateRule(entry, { path: rest, index: address.index }, replacement)
        return updated ? [updated] : []
      }) }
  return next.filters.length || next.groups.length ? next : null
}

function GroupChips({ group, columns, path = [], onEdit, onRemove }: {
  group: GridFilterGroup
  columns: GridColumnDefinition[]
  path?: number[]
  onEdit?: (address: RuleAddress, rule: GridFilterEntry) => void
  onRemove: (address: RuleAddress) => void
}) {
  useUiLocale()
  const connector = t(group.operator === 'and' ? 'grid.and' : 'grid.or')
  return <span className="inline-flex min-w-0 max-w-full flex-wrap items-center gap-1 rounded-md border border-border bg-accent p-1 text-xs text-accent-foreground">
    <span className="font-semibold">(</span>
    {group.filters.map((rule, index) => {
      const column = columns.find((entry) => entry.key === rule.id)
      const description = `${column?.title ?? rule.id}: ${operatorLabel(rule.operator)} ${formatFilterValue(column, rule.operator, rule.value)}`.trim()
      const address = { path, index }
      const location = [...path.map((entry) => entry + 1), index + 1].join('.')
      return <span key={index} className="inline-flex min-w-0 max-w-full items-center gap-1">
        {index > 0 && <span className="font-medium text-muted-foreground">{connector}</span>}
        {onEdit ? <button type="button" className="min-h-6 min-w-0 wrap-anywhere rounded-full bg-card px-2 py-1 text-left text-foreground hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
          aria-label={t('grid.editGroupRule', { location, description })}
          onClick={() => onEdit(address, rule)}>{description}</button> : <span className="min-w-0 wrap-anywhere">{description}</span>}
        <button type="button" className="inline-flex size-6 shrink-0 items-center justify-center rounded-full hover:bg-secondary focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
          aria-label={t('grid.removeGroupRule', { location, description })} onClick={() => onRemove(address)}><X className="size-3" aria-hidden="true" /></button>
      </span>
    })}
    {group.groups.map((child, index) => <span key={index} className="inline-flex min-w-0 max-w-full flex-wrap items-center gap-1">
      {(index > 0 || group.filters.length > 0) && <span className="font-medium text-muted-foreground">{connector}</span>}
      <GroupChips group={child} columns={columns} path={[...path, index]} onEdit={onEdit} onRemove={onRemove} />
    </span>)}
    <span className="font-semibold">)</span>
  </span>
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
  useUiLocale()
  const [draft, setDraft] = useState<GridFilterGroup | null>(null)
  const [editing, setEditing] = useState<{ address: RuleAddress; rule: GridFilterEntry; original: GridFilterGroup } | null>(null)
  const candidate = editing && group === editing.original
    ? updateRule(group, editing.address, editing.rule) : null
  const preparedRule = candidate ? prepareFilterGroup(candidate, columns) : null

  if (!draft || !showEditor) {
    return (
      <>
        {showActive && group && (
          <>
            <span className="rounded-full border border-border bg-muted/60 px-2.5 py-1 text-xs">
              {t('grid.groupSummary', { operator: t(group.operator === 'and' ? 'grid.and' : 'grid.or'), count: filterGroupSize(group).rules })}
            </span>
            <GroupChips group={group} columns={columns}
              onEdit={showEditor ? (address, rule) => setEditing({ address, rule, original: group }) : undefined}
              onRemove={(address) => { setEditing(null); onChange(updateRule(group, address, null)) }} />
          </>
        )}
        {showEditor && (group || (columns.length > 0 && flatCount < maxFilterRules)) && (
          <Button type="button" size="sm" variant="outline" onClick={() => { setEditing(null); setDraft(group ?? emptyGroup()) }}>
            {group ? t('grid.editGroup') : t('grid.addGroup')}
          </Button>
        )}
        {showActive && group && (
          <Button type="button" size="sm" variant="ghost" onClick={() => { setEditing(null); onChange(null) }}>{t('grid.removeGroup')}
          </Button>
        )}
        {showEditor && editing && group === editing.original && (
          <form className="flex min-w-0 max-w-full flex-wrap items-center gap-2 rounded-lg border border-border bg-card p-2"
            onSubmit={(event) => {
              event.preventDefault()
              if (preparedRule) { onChange(preparedRule); setEditing(null) }
            }}>
            <DataGridFilterFields columns={columns} rule={editing.rule}
              onChange={(rule) => setEditing({ ...editing, rule })} />
            <Button type="submit" size="sm" disabled={!preparedRule}>{t('grid.applyRule')}</Button>
            <Button type="button" size="sm" variant="ghost" onClick={() => setEditing(null)}>{t('common.cancel')}</Button>
          </form>
        )}
      </>
    )
  }

  const size = filterGroupSize(draft)
  const ruleCount = size.rules + flatCount
  const prepared = ruleCount <= maxFilterRules ? prepareFilterGroup(draft, columns) : null
  return (
    <form
      className="w-full min-w-0 space-y-2"
      onSubmit={(event) => {
        event.preventDefault()
        if (prepared) {
          onChange(prepared)
          setDraft(null)
        }
      }}
    >
      <p className="text-sm text-muted-foreground">
        {t('grid.groupRulesLimit', { rules: maxFilterRules, depth: maxFilterDepth })}
      </p>
      <FilterGroupEditor
        group={draft}
        columns={columns}
        depth={1}
        label={t('grid.filterGroup')}
        canAddRule={ruleCount < maxFilterRules}
        canAddGroup={size.groups < maxFilterGroups && ruleCount < maxFilterRules}
        onChange={setDraft}
      />
      <div className="flex gap-2">
        <Button type="submit" size="sm" disabled={!prepared}>{t('grid.applyGroup')}</Button>
        <Button type="button" size="sm" variant="ghost" onClick={() => setDraft(null)}>{t('common.cancel')}</Button>
      </div>
    </form>
  )
}
