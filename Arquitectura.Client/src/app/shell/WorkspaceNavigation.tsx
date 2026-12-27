import { useId, useRef, useState } from 'react'
import { Link, NavLink } from 'react-router-dom'
import { Menu, PanelLeftClose, PanelLeftOpen, House, Building2, CloudSun, Blocks, ClipboardList, FileUp, ShieldCheck, CalendarRange, Settings2, Hash, ChartNoAxesCombined, ListChecks, Inbox, History, LayoutDashboard, Star, type LucideIcon } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { t, useUiLocale, type UiTextKey } from '@/lib/uiText'
import {
  globalRoutes, globalPath, scopedPath, visibleScopedRoutes, navigationGroupLabels,
  type NavigationGroup,
} from '@/app/routing/navigation'
import type { OrganizationId } from '@/modules/organizations'

const routeIcons: Record<string, LucideIcon> = {
  home: House, organization: Building2, weather: CloudSun, components: Blocks, overview: LayoutDashboard,
  requests: ClipboardList, imports: FileUp, admin: ShieldCheck, 'work-context': CalendarRange,
  settings: Settings2, 'document-series': Hash, dashboard: ChartNoAxesCombined, jobs: ListChecks,
  inbox: Inbox, audit: History,
}

interface MenuEntry {
  id: string
  labelKey: UiTextKey
  group: NavigationGroup
  href: string
  favorite: boolean
  scope: 'global' | 'organization'
}

function readFavorites(key: string): string[] {
  try {
    const value: unknown = JSON.parse(localStorage.getItem(key) ?? '[]')
    return Array.isArray(value) ? value.filter((id): id is string => typeof id === 'string').slice(0, 20) : []
  } catch { return [] }
}

function MenuEntries({ entries, globalKey, scopedKey, compact, onNavigate }: {
  entries: readonly MenuEntry[]
  globalKey: string
  scopedKey: string | undefined
  compact: boolean
  onNavigate: () => void
}) {
  const [globalFavorites, setGlobalFavorites] = useState(() => readFavorites(globalKey))
  const [scopedFavorites, setScopedFavorites] = useState(() => scopedKey ? readFavorites(scopedKey) : [])
  const isFavorite = (entry: MenuEntry) => (entry.scope === 'global' ? globalFavorites : scopedFavorites).includes(entry.id)
  function toggleFavorite(entry: MenuEntry) {
    const global = entry.scope === 'global'
    const key = global ? globalKey : scopedKey
    if (!key) return
    const stored = global ? globalFavorites : scopedFavorites
    const available = stored.filter(id => entries.some(item => item.scope === entry.scope && item.favorite && item.id === id))
    const next = available.includes(entry.id) ? available.filter(item => item !== entry.id) : [...available, entry.id].slice(0, 20)
    if (global) setGlobalFavorites(next)
    else setScopedFavorites(next)
    try { localStorage.setItem(key, JSON.stringify(next)) } catch { /* browser storage unavailable */ }
  }
  const groups: NavigationGroup[] = ['home', 'operations', 'administration', 'monitoring', 'laboratory']
  const favorites = entries.filter(entry => entry.favorite && isFavorite(entry))
  return <>
    {groups.filter(group => entries.some(entry => entry.group === group)).map(group => <section key={group} className="space-y-1">
      {group !== 'home' && <h3 className={`px-2 pt-2 text-xs font-semibold uppercase tracking-wide text-muted-foreground ${compact ? 'lg:sr-only' : ''}`}>{t(navigationGroupLabels[group])}</h3>}
      {entries.filter(entry => entry.group === group).map(entry => {
        const Icon = routeIcons[entry.id] ?? LayoutDashboard
        return <div key={entry.id} className="flex min-w-0 items-center gap-1">
          <NavLink end to={entry.href} onClick={onNavigate} title={t(entry.labelKey)}
            aria-label={t(entry.labelKey)}
            className={({ isActive }) => `flex min-w-0 flex-1 items-center gap-2 rounded-md border-l-2 px-2 py-2 text-sm min-h-10 max-lg:min-h-11 focus-visible:outline-2 focus-visible:outline-ring focus-visible:outline-offset-2 ${compact ? 'lg:justify-center lg:px-0' : ''} ` +
              (isActive ? 'border-primary bg-accent font-semibold text-accent-foreground' : 'border-transparent hover:bg-muted')}>
            <Icon className="size-4 shrink-0" aria-hidden="true"/>
            <span className={`min-w-0 break-words ${compact ? 'lg:sr-only' : ''}`}>{t(entry.labelKey)}</span>
          </NavLink>
          {entry.favorite && <button type="button" className={`rounded-md p-2 text-muted-foreground hover:bg-muted focus-visible:outline-2 focus-visible:outline-ring ${compact ? 'lg:hidden' : ''}`}
            aria-label={t('workspace.favorite', { name: t(entry.labelKey) })}
            aria-pressed={isFavorite(entry)} onClick={() => toggleFavorite(entry)}>
            <Star className={`size-4 ${isFavorite(entry) ? 'fill-primary text-primary' : ''}`} aria-hidden="true"/>
          </button>}
        </div>
      })}
    </section>)}
    {!!favorites.length && <section className={`border-t pt-2 space-y-1 ${compact ? 'lg:hidden' : ''}`}>
      <h3 className="px-2 text-xs font-semibold uppercase tracking-wide text-muted-foreground">{t('workspace.favorites')}</h3>
      {favorites.map(entry => <Link key={entry.id} to={entry.href} onClick={onNavigate}
        className="flex items-center gap-2 rounded-md px-2 py-2 text-sm hover:bg-muted focus-visible:outline-2 focus-visible:outline-ring"><Star className="size-3 shrink-0 fill-primary text-primary" aria-hidden="true"/>{t(entry.labelKey)}</Link>)}
    </section>}
  </>
}

interface Props {
  userId: number
  scope?: { organizationId: OrganizationId; permissions: readonly string[] }
  desktopExpanded: boolean
  onDesktopExpandedChange: (expanded: boolean) => void
}

function desktopViewport() {
  return typeof window.matchMedia === 'function'
    ? window.matchMedia('(min-width: 64rem)').matches : window.innerWidth >= 1024
}

/** Real route links: navigation no longer owns or keeps inactive module contents mounted. */
export function WorkspaceNavigation({ userId, scope, desktopExpanded, onDesktopExpandedChange }: Props) {
  useUiLocale()
  const id = useId()
  const mobileToggle = useRef<HTMLButtonElement>(null)
  const desktopToggle = useRef<HTMLButtonElement>(null)
  const [mobileOpen, setMobileOpen] = useState(false)
  function closeMobile() {
    if (mobileOpen) { setMobileOpen(false); mobileToggle.current?.focus() }
  }
  function closeDesktop() {
    if (desktopExpanded) { onDesktopExpandedChange(false); desktopToggle.current?.focus() }
  }
  function closeOnEscape(event: React.KeyboardEvent) {
    if (event.key !== 'Escape') return
    if (desktopViewport() && desktopExpanded) { event.preventDefault(); closeDesktop() }
    else if (!desktopViewport() && mobileOpen) { event.preventDefault(); closeMobile() }
  }
  const desktopLabel = t(desktopExpanded ? 'nav.menu.collapse' : 'nav.menu.expand')
  const globalKey = `arquitectura-workspace-favorites:${userId}:global`
  const scopedKey = scope && `arquitectura-workspace-favorites:${userId}:${scope.organizationId}`
  const global: MenuEntry[] = globalRoutes.map(route => ({
    ...route, href: globalPath(route.id), favorite: route.id !== 'home', scope: 'global',
  }))
  const scoped: MenuEntry[] = scope ? visibleScopedRoutes(scope.permissions).map(route => ({
    ...route, href: scopedPath(route.id, scope.organizationId), favorite: route.id !== 'overview', scope: 'organization',
  })) : []
  return <aside className="self-start min-w-0 space-y-2">
    <Button ref={desktopToggle} type="button" variant="outline" aria-expanded={desktopExpanded} aria-controls={id}
      aria-label={desktopLabel} title={desktopLabel} className={`hidden lg:flex w-full ${desktopExpanded ? 'justify-start' : 'justify-center px-0'}`}
      onClick={() => onDesktopExpandedChange(!desktopExpanded)} onKeyDown={closeOnEscape}>
      {desktopExpanded ? <PanelLeftClose className="size-4" aria-hidden="true"/> : <PanelLeftOpen className="size-4" aria-hidden="true"/>}
      {desktopExpanded && <span className="ml-2">{desktopLabel}</span>}
    </Button>
    <Button ref={mobileToggle} type="button" variant="outline" aria-expanded={mobileOpen} aria-controls={id}
      className="lg:hidden w-full justify-start min-h-11" onClick={() => setMobileOpen(previous => !previous)}
      onKeyDown={closeOnEscape}>
      <Menu className="mr-2 size-4" aria-hidden="true"/>{t('workspace.modules')}
    </Button>
    <nav id={id} aria-label={t('workspace.navigation')}
      className={`${mobileOpen ? 'block' : 'hidden'} lg:block rounded-lg border bg-card p-2 ${desktopExpanded ? 'space-y-3' : 'space-y-2 lg:px-1'}`}
      onKeyDown={closeOnEscape}>
      <h2 className={`px-2 text-sm font-semibold ${desktopExpanded ? '' : 'lg:sr-only'}`}>{t('workspace.modules')}</h2>
      <MenuEntries key={globalKey + ':' + (scopedKey ?? '')} entries={[...global, ...scoped]} globalKey={globalKey}
        scopedKey={scopedKey} compact={!desktopExpanded} onNavigate={() => { if (!desktopViewport()) closeMobile() }}/>
    </nav>
  </aside>
}
