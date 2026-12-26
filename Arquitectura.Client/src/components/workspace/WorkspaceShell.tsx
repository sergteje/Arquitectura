import { useId, useImperativeHandle, useRef, useState, type ReactNode, type Ref } from 'react'
import { t, useUiLocale, type UiTextKey } from '@/lib/uiText'

export interface WorkspaceSection { id: string; label: UiTextKey; content: ReactNode }
export interface WorkspaceShellHandle { navigate:(id:string,after?:()=>void)=>void }
interface Props {
  ref?: Ref<WorkspaceShellHandle>
  sections: readonly WorkspaceSection[]
  storageKey: string
  requestLeave: (action: () => void) => void
  compact?: boolean
  toolbar?: (navigate: (id: string, after?: () => void) => void) => ReactNode
}

function readFavorites(key: string): string[] {
  try {
    const value: unknown = JSON.parse(localStorage.getItem(key) ?? '[]')
    return Array.isArray(value) ? value.filter((id): id is string => typeof id === 'string').slice(0, 20) : []
  } catch { return [] }
}

/** Mount each module once; switching views never duplicates queries or form state. */
export function WorkspaceShell({ sections, storageKey, requestLeave, toolbar, compact = false, ref }: Props) {
  useUiLocale()
  const baseId = useId()
  const [selected, setSelected] = useState('overview')
  const [open, setOpen] = useState<string[]>([])
  const [storedFavorites, setFavorites] = useState(() => readFavorites(storageKey))
  const tabRefs = useRef(new Map<string, HTMLButtonElement>())
  const available = new Set(sections.map(s => s.id))
  const active = selected === 'overview' || available.has(selected) ? selected : 'overview'
  const tabs = ['overview', ...open.filter(id => available.has(id))]
  const favorites = storedFavorites.filter(id => available.has(id))
  const label = (id: string) => id === 'overview' ? t('workspace.overview') : t(sections.find(s => s.id === id)!.label)
  function navigate(id: string, after?: () => void) {
    if (id !== 'overview' && !available.has(id)) return
    requestLeave(() => {
      if (id !== 'overview') setOpen(previous => previous.includes(id) ? previous : [...previous, id])
      setSelected(id)
      after?.()
    })
  }
  useImperativeHandle(ref,()=>({navigate}))
  function toggleFavorite(id: string) {
    const next = favorites.includes(id) ? favorites.filter(item => item !== id) : [...favorites,id]
    setFavorites(next)
    try { localStorage.setItem(storageKey, JSON.stringify(next)) } catch { /* browser storage unavailable */ }
  }
  function close(id: string) {
    if (id === 'overview') return
    requestLeave(() => {
      setOpen(previous => previous.filter(item => item !== id))
      if (active === id) setSelected('overview')
      tabRefs.current.get(active === id ? 'overview' : active)?.focus()
    })
  }
  function onTabKey(event: React.KeyboardEvent<HTMLButtonElement>, id: string) {
    const index = tabs.indexOf(id)
    const target = event.key === 'ArrowRight' ? tabs[(index+1)%tabs.length]
      : event.key === 'ArrowLeft' ? tabs[(index+tabs.length-1)%tabs.length]
      : event.key === 'Home' ? tabs[0] : event.key === 'End' ? tabs[tabs.length-1] : null
    if (target) { event.preventDefault(); tabRefs.current.get(target)?.focus() }
    if (event.key === 'Delete' && id !== 'overview') { event.preventDefault(); close(id) }
  }
  return <div className="space-y-4">
    {toolbar?.(navigate)}
    <div className={compact ? "space-y-3" : "grid gap-4 lg:grid-cols-[minmax(10rem,13rem)_minmax(0,1fr)]"}>
      <nav aria-label={t('workspace.navigation')} className="self-start rounded-lg border bg-card p-3 space-y-3">
        <h3 className="font-semibold">{t('workspace.modules')}</h3>
        <div className={compact ? "flex flex-wrap gap-2" : "grid grid-cols-2 lg:grid-cols-1 gap-1"}>
          {sections.map(section => <div key={section.id} className="flex items-center gap-1">
            <button type="button" className="grow text-left rounded px-2 py-2 text-sm hover:bg-muted focus-visible:outline-2" aria-current={active === section.id ? 'page' : undefined} onClick={() => navigate(section.id)}>{t(section.label)}</button>
            <button type="button" className="rounded px-2 py-2 hover:bg-muted focus-visible:outline-2" aria-label={t('workspace.favorite', { name: t(section.label) })} aria-pressed={favorites.includes(section.id)} onClick={() => toggleFavorite(section.id)}>{favorites.includes(section.id) ? '★' : '☆'}</button>
          </div>)}
        </div>
        {!!favorites.length && <div className="border-t pt-2 space-y-1">
          <h3 className="text-sm font-semibold">{t('workspace.favorites')}</h3>
          {favorites.map(id => <button key={id} type="button" className="block rounded px-2 py-1 text-sm hover:bg-muted" onClick={() => navigate(id)}>{label(id)}</button>)}
        </div>}
      </nav>
      <div className="min-w-0 space-y-3">
        <div className="flex flex-wrap gap-2 items-center">
          <div role="tablist" aria-label={t('workspace.tabs')} className="flex gap-1 flex-wrap">
            {tabs.map(id => <button key={id} type="button" role="tab" id={baseId+id} aria-controls={baseId+'panel'} aria-selected={active === id} tabIndex={active === id ? 0 : -1}
              ref={node => { if (node) tabRefs.current.set(id,node); else tabRefs.current.delete(id) }}
              onKeyDown={event => onTabKey(event,id)} onClick={() => navigate(id)}
              className={'rounded-md border px-3 py-2 text-sm focus-visible:outline-2 '+(active === id ? 'bg-primary text-primary-foreground' : 'bg-card')}>{label(id)}</button>)}
          </div>
          {tabs.filter(id => id !== 'overview').map(id => <button type="button" key={id} className="rounded px-2 py-1 text-sm hover:bg-muted" aria-label={t('workspace.closeTab',{name:label(id)})} onClick={() => close(id)}>× {label(id)}</button>)}
        </div>
        <div role="tabpanel" id={baseId+'panel'} aria-labelledby={baseId+active} className="space-y-5 min-w-0">
          {sections.map(section => <div key={section.id} hidden={active !== 'overview' && active !== section.id}>{section.content}</div>)}
        </div>
      </div>
    </div>
  </div>
}
