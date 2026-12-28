import { useId, useRef, useState, type KeyboardEvent } from 'react'
import { Check, ChevronDown, ChevronRight, Folder, FileText } from 'lucide-react'
import { Input } from '@/components/ui/input'
import { Button } from '@/components/ui/button'
import { Label } from '@/components/ui/label'
import { cn } from '@/lib/utils'
import { t, useUiLocale } from '@/lib/uiText'
import { InlineFeedback } from './operationalFeedback'

export interface HierarchyNode {
  id: string
  label: string
  children?: readonly HierarchyNode[]
  /** Branches are navigable but not selectable unless explicitly enabled. */
  selectable?: boolean
  disabled?: boolean
}

interface TreeItem {
  id: string
  label: string
  path: readonly string[]
  parentId: string | null
  depth: number
  index: number
  branch: boolean
  selectable: boolean
  disabled: boolean
}

// This is an intentionally bounded, local selector. Large server trees need a
// scoped loader with an explicit paging contract rather than a full download.
const maxNodes = 500
const maxDepth = 12

function indexTree(nodes: readonly HierarchyNode[]) {
  const items: TreeItem[] = []
  const byId = new Map<string, TreeItem>()
  function visit(children: readonly HierarchyNode[], parent: TreeItem | null, depth: number): boolean {
    if (depth > maxDepth && children.length) return false
    for (const node of children) {
      if (items.length >= maxNodes || !node.id.trim() || !node.label.trim() || byId.has(node.id)) return false
      const branch = Boolean(node.children?.length)
      const item: TreeItem = {
        id: node.id, label: node.label, path: [...(parent?.path ?? []), node.label],
        parentId: parent?.id ?? null, depth, index: items.length, branch,
        selectable: node.selectable ?? !branch, disabled: Boolean(parent?.disabled || node.disabled),
      }
      items.push(item)
      byId.set(item.id, item)
      if (node.children && !visit(node.children, item, depth + 1)) return false
    }
    return true
  }
  return visit(nodes, null, 1) ? { items, byId } : null
}

function normalized(value: string) {
  return value.normalize('NFD').replace(/\p{Diacritic}/gu, '').toLocaleLowerCase()
}

interface HierarchicalSelectorProps {
  label: string
  nodes: readonly HierarchyNode[]
  selectedIds: readonly string[]
  onSelectionChange: (ids: string[]) => void
  multiple?: boolean
  readOnly?: boolean
  disabled?: boolean
  status?: 'ready' | 'loading' | 'error'
}

/** Controlled local hierarchy. For a different organization/source, reset selection
 * and key this component by that scope; it has no API, session or cache of its own. */
export function HierarchicalSelector({ label, nodes, selectedIds, onSelectionChange,
  multiple = false, readOnly = false, disabled = false, status = 'ready', }: HierarchicalSelectorProps) {
  useUiLocale()
  const id = useId()
  const treeRef = useRef<HTMLDivElement>(null)
  const searchRef = useRef<HTMLInputElement>(null)
  const [query, setQuery] = useState('')
  const [expanded, setExpanded] = useState<Set<string>>(() => new Set())
  const [activeId, setActiveId] = useState<string | null>(null)
  const model = status === 'ready' ? indexTree(nodes) : null
  const search = normalized(query.trim())
  const included = new Set<string>()
  if (search && model) {
    for (const item of model.items) {
      if (!normalized([item.id, ...item.path].join(' / ')).includes(search)) continue
      let ancestor: TreeItem | undefined = item
      while (ancestor) {
        included.add(ancestor.id)
        ancestor = ancestor.parentId === null ? undefined : model.byId.get(ancestor.parentId)
      }
    }
  }
  const visible: TreeItem[] = []
  const shown = new Set<string>()
  for (const item of model?.items ?? []) {
    if (search ? !included.has(item.id) : item.parentId !== null && (!shown.has(item.parentId) || !expanded.has(item.parentId))) continue
    visible.push(item)
    shown.add(item.id)
  }
  const active = visible.find(item => item.id === activeId) ?? visible[0]
  const validIds = [...new Set(selectedIds)].filter(value => {
    const item = model?.byId.get(value)
    return item?.selectable && !item.disabled
  })
  const selection = multiple ? validIds : validIds.slice(0, 1)
  const invalidSelection = Boolean(model && selection.length !== selectedIds.length)
  const elementId = (item: TreeItem) => `${id}-item-${item.index}`
  const isExpanded = (item: TreeItem) => search ? visible.some(child => child.parentId === item.id) : expanded.has(item.id)
  const siblingCount = new Map<string | null, number>()
  const siblingPosition = new Map<string | null, number>()
  for (const item of visible) siblingCount.set(item.parentId, (siblingCount.get(item.parentId) ?? 0) + 1)

  function focus(item: TreeItem) {
    setActiveId(item.id)
    treeRef.current?.focus({ preventScroll: true })
    document.getElementById(elementId(item))?.scrollIntoView?.({ block: 'nearest' })
  }
  function expand(item: TreeItem) {
    if (!item.branch || disabled || item.disabled || search) return
    setExpanded(previous => {
      const next = new Set(previous)
      if (next.has(item.id)) next.delete(item.id)
      else next.add(item.id)
      return next
    })
  }
  function activate(item: TreeItem) {
    if (disabled || item.disabled) return
    if (!item.selectable) { expand(item); return }
    if (readOnly || invalidSelection) return
    const selected = selection.includes(item.id)
    if (multiple) onSelectionChange(selected ? selection.filter(value => value !== item.id) : [...selection, item.id])
    else if (!selected) onSelectionChange([item.id])
  }
  function onTreeKey(event: KeyboardEvent<HTMLDivElement>) {
    if (disabled || !active) return
    const index = visible.indexOf(active)
    let target: TreeItem | undefined
    switch (event.key) {
      case 'ArrowDown': target = visible[index + 1]; break
      case 'ArrowUp': target = visible[index - 1]; break
      case 'Home': target = visible[0]; break
      case 'End': target = visible[visible.length - 1]; break
      case 'ArrowRight':
        if (active.branch && !isExpanded(active)) expand(active)
        else target = visible.find(item => item.parentId === active.id)
        break
      case 'ArrowLeft':
        if (active.branch && isExpanded(active) && !search) expand(active)
        else target = visible.find(item => item.id === active.parentId)
        break
      case 'Enter': case ' ': activate(active); break
      case 'Escape': searchRef.current?.focus(); break
      default: return
    }
    event.preventDefault()
    if (target) focus(target)
  }

  return <div className="min-w-0 space-y-3" aria-busy={status === 'loading' || undefined}>
    <Label htmlFor={`${id}-search`}>{label}</Label>
    <Input ref={searchRef} id={`${id}-search`} type="search" value={query} disabled={disabled || status !== 'ready'}
      placeholder={t('hierarchy.search')} onChange={event => { setQuery(event.target.value); setActiveId(null) }}
      onKeyDown={event => {
        if (event.key === 'ArrowDown' && visible.length) { event.preventDefault(); focus(visible[0]) }
      }}/>
    <p id={`${id}-hint`} className="text-xs text-muted-foreground">{t('hierarchy.keyboard')}</p>
    {status === 'loading' ? <InlineFeedback tone="info" role="status">{t('lookup.loading')}</InlineFeedback>
      : status === 'error' ? <InlineFeedback tone="destructive" role="alert">{t('lookup.failed')}</InlineFeedback>
      : !model ? <InlineFeedback tone="destructive" role="alert">{t('hierarchy.invalid')}</InlineFeedback>
      : !visible.length ? <InlineFeedback tone="neutral" role="status">{t('lookup.empty')}</InlineFeedback>
      : <div ref={treeRef} role="tree" aria-label={label} aria-describedby={`${id}-hint`}
          aria-multiselectable={multiple || undefined} aria-readonly={readOnly || undefined} aria-disabled={disabled || undefined}
          aria-activedescendant={active && elementId(active)} tabIndex={disabled ? -1 : 0} onKeyDown={onTreeKey}
          className="group max-h-72 overflow-y-auto rounded-md border bg-card p-1 focus-visible:outline-2 focus-visible:outline-ring focus-visible:outline-offset-2">
        {visible.map(item => {
          const selected = selection.includes(item.id)
          const open = isExpanded(item)
          const pos = (siblingPosition.get(item.parentId) ?? 0) + 1
          siblingPosition.set(item.parentId, pos)
          return <div key={item.id} id={elementId(item)} role="treeitem" aria-label={item.label}
            aria-level={item.depth} aria-posinset={pos} aria-setsize={siblingCount.get(item.parentId)}
            aria-expanded={item.branch ? open : undefined} aria-selected={item.selectable ? selected : undefined}
            aria-disabled={disabled || item.disabled || undefined}
            onClick={() => { if (!disabled) { focus(item); activate(item) } }}
            className={cn('flex min-h-10 items-center gap-1 rounded px-2 py-1 text-sm',
              selected ? 'bg-primary/10 text-primary' : 'hover:bg-accent', active?.id === item.id && 'group-focus:ring-1 group-focus:ring-ring',
              item.disabled || disabled ? 'cursor-not-allowed opacity-50' : 'cursor-pointer')}
            style={{ paddingInlineStart: 4 + (item.depth - 1) * 12 }}>
            <span aria-hidden="true" onClick={event => { event.stopPropagation(); if (!disabled) { focus(item); expand(item) } }}
              className="flex size-8 shrink-0 items-center justify-center">
              {item.branch ? open ? <ChevronDown className="size-4"/> : <ChevronRight className="size-4"/> : null}
            </span>
            {item.branch ? <Folder aria-hidden="true" className="size-4 shrink-0 text-muted-foreground"/> : <FileText aria-hidden="true" className="size-4 shrink-0 text-muted-foreground"/>}
            <span className="min-w-0 flex-1 break-words">{item.label}</span>
            {selected && <Check aria-hidden="true" className="size-4 shrink-0"/>}
          </div>
        })}
      </div>}
    {model && <div className="min-w-0 space-y-2">
      {invalidSelection && <InlineFeedback tone="warning" role="alert">{t('hierarchy.invalidSelection')}</InlineFeedback>}
      <div role="status" className="space-y-1 text-sm text-muted-foreground">
        <p className="font-medium text-foreground">{t('hierarchy.selection')}</p>
        {selection.length ? <ul className="space-y-1">
          {selection.map(value => <li key={value} className="break-words">{model.byId.get(value)?.path.join(' / ')} <span className="font-mono text-xs">({value})</span></li>)}
        </ul> : <p>{t('hierarchy.none')}</p>}
      </div>
      <Button type="button" size="sm" variant="outline" disabled={disabled || readOnly || !selectedIds.length}
        onClick={() => onSelectionChange([])}>{t('hierarchy.clear')}</Button>
    </div>}
  </div>
}
