import { useCallback, useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { Link, Outlet, useMatch, useNavigate, useLocation } from 'react-router-dom'
import { Header } from '@/components/Header'
import { RequestSearch } from '@/components/workspace/RequestSearch'
import { Toaster } from '@/components/ui/sonner'
import { FormLeaveConfirmation, useFormLeaveGuard, type FormStatus } from '@/components/common'
import { useTheme } from '@/lib/theme'
import { t, useUiLocale, type UiTextKey } from '@/lib/uiText'
import { useAuthStore, isCurrentSession, revokeSession } from '@/modules/auth'
import {
  OrganizationScopeBoundary, OrganizationSelector, VerifiedSummary, useOrganizationNavigation,
  useOrganizationScope, parseOrganizationId, type OrganizationId, type OrganizationScope,
} from '@/modules/organizations'
import { canAccessScopedRoute, canReadRequests, getScopedRoute, globalPath, globalRoutes, navigationGroupLabels, scopedPath, type ScopedRoute } from '@/app/routing/navigation'
import { useOpenRequest } from '@/app/routing/requestNavigation'
import { clearStartupIntent } from '@/app/routing/startupIntent'
import type { WorkspaceOutletContext } from '@/app/routing/ModuleRoutes'
import { WorkspaceNavigation } from './WorkspaceNavigation'
import { WorkspaceCommandPalette } from './WorkspaceCommandPalette'

const clean: FormStatus = { dirty: false, saving: false }

function Breadcrumb({ group, label }: { group?: UiTextKey; label: UiTextKey }) {
  return <nav aria-label={t('workspace.breadcrumb')} className="min-w-0 text-[0.8125rem] text-muted-foreground">
    <ol className="flex flex-wrap items-center gap-2">
      {group && group !== label && <li>{t(group)} <span aria-hidden="true" className="ml-1">/</span></li>}
      <li aria-current="page" className="font-semibold text-foreground">{t(label)}</li>
    </ol>
  </nav>
}

function ScopeObserver({ onScope, children }: { onScope: (scope: OrganizationScope | null) => void; children: ReactNode }) {
  const scope = useOrganizationScope()
  useLayoutEffect(() => { onScope(scope); return () => onScope(null) }, [scope, onScope])
  return <>{children}</>
}

function ScopedContents({ route, context }: { route: ScopedRoute; context: WorkspaceOutletContext }) {
  useUiLocale()
  const scope = useOrganizationScope()
  const openRequest = useOpenRequest()
  const allowed = canAccessScopedRoute(route.id, scope.permissions)
  return <>
    {allowed && <Breadcrumb group={navigationGroupLabels[route.group]} label={route.labelKey}/>}
    <VerifiedSummary expanded={route.id === 'overview'}/>
    {canReadRequests(scope.permissions) && <RequestSearch onOpen={openRequest}/>}
    {allowed ? <Outlet context={context}/> : <div className="rounded-lg border bg-card p-4 space-y-3">
      <p role="alert">{t('organization.denied')}</p>
      <Link to={scopedPath('overview', scope.organizationId)} className="text-sm underline">{t('workspace.overview')}</Link>
    </div>}
  </>
}

interface NavigationBodyProps {
  organizationId: OrganizationId | null
  scopedRoute?: ScopedRoute
  scopedIntent: boolean
  epoch: number
  userId: number
  onScope: (scope: OrganizationScope | null) => void
  desktopExpanded: boolean
  onDesktopExpandedChange: (expanded: boolean) => void
  editor: Pick<WorkspaceOutletContext, 'onStatusChange' | 'requestLeave' | 'clearLeave' | 'afterSave'>
}

/** Keyed by organization intent, so old scoped content is unmounted before a new route can resolve. */
function NavigationBody({ organizationId, scopedRoute, scopedIntent, epoch, userId, onScope,
  desktopExpanded, onDesktopExpandedChange, editor }: NavigationBodyProps) {
  useUiLocale()
  const navigate = useNavigate()
  const { pathname } = useLocation()
  const globalRoute = globalRoutes.find(route => route.path === pathname)
  const navigation = useOrganizationNavigation(organizationId, epoch, userId, isCurrentSession)
  const context: WorkspaceOutletContext = {
    ...editor, epoch, userId, refreshAccess: navigation.refresh,
  }
  function select(id: OrganizationId | null) {
    // All route navigation goes through the router blocker, never through the
    // manual modal requestLeave guard as that would require two confirmations.
    if (!id) { void navigate(globalPath('organization')); return }
    if (!navigation.canSelect(id)) return
    if (id === organizationId) {
      if (!navigation.verified) navigation.retrySelection(id)
      return
    }
    void navigate(scopedPath(scopedRoute?.id ?? 'overview', id))
  }

  return <main className="mx-auto w-full max-w-screen-2xl px-3 py-4 sm:px-6 lg:py-6 space-y-4">
    <div className="flex flex-wrap items-start gap-3">
      <div className="min-w-0 flex-1"><OrganizationSelector navigation={navigation} onSelect={select}/></div>
      <WorkspaceCommandPalette scope={navigation.verified?.context}
        requestSearchAvailable={scopedIntent && !!scopedRoute && !!navigation.verified && canReadRequests(navigation.verified.context.permissions)}/>
    </div>
    <div className={`grid gap-4 lg:gap-6 items-start ${desktopExpanded
      ? 'lg:grid-cols-[14rem_minmax(0,1fr)]'
      : 'lg:grid-cols-[3.25rem_minmax(0,1fr)]'}`}>
      <WorkspaceNavigation userId={userId} scope={navigation.verified?.context}
        desktopExpanded={desktopExpanded} onDesktopExpandedChange={onDesktopExpandedChange}/>
      <div className="min-w-0 space-y-4">
        {!scopedIntent && globalRoute && <Breadcrumb group={navigationGroupLabels[globalRoute.group]} label={globalRoute.labelKey}/>}
        {scopedIntent
          ? scopedRoute && navigation.verified
            ? <OrganizationScopeBoundary {...navigation.verified}>
                <ScopeObserver onScope={onScope}><ScopedContents route={scopedRoute} context={context}/></ScopeObserver>
              </OrganizationScopeBoundary>
            : !organizationId && <p role="alert">{t('organization.unavailable')}</p>
          : <Outlet context={context}/>}
      </div>
    </div>
  </main>
}

/** Persistent authenticated shell and the only editor navigation blocker. */
export function AuthenticatedShell() {
  useUiLocale()
  const user = useAuthStore(state => state.user)
  const epoch = useAuthStore(state => state.sessionEpoch)
  const { resolvedTheme } = useTheme()
  const routeMatch = useMatch('/organizations/:organizationId/*')
  const scopedRoute = routeMatch ? getScopedRoute(routeMatch.params['*']) : undefined
  const organizationId = scopedRoute ? parseOrganizationId(routeMatch?.params.organizationId) : null
  const [status, setStatus] = useState<FormStatus>(clean)
  const [desktopExpanded, setDesktopExpanded] = useState(true)
  const activeScope = useRef<OrganizationScope | null>(null)
  const allowCommittedClose = useRef(false)
  const guard = useFormLeaveGuard(status, () =>
    isCurrentSession(epoch) && useAuthStore.getState().isAuthenticated && !allowCommittedClose.current &&
    (!routeMatch || activeScope.current?.isCurrent() === true))
  const onScope = useCallback((scope: OrganizationScope | null) => { activeScope.current = scope }, [])
  useLayoutEffect(() => { clearStartupIntent() }, [])

  function afterSave(action: () => void) {
    // An acknowledged successful write closes directly, not via a second
    // dirty prompt before React commits the clean state.
    setStatus(clean)
    guard.cancelLeave()
    allowCommittedClose.current = true
    try { action() } finally { allowCommittedClose.current = false }
  }
  if (!user) return null
  return <div className="min-h-screen bg-background text-foreground">
    <Header user={{ firstName: user.firstName, lastName: user.lastName, emailConfirmed: user.emailConfirmed }}
      onLogout={() => guard.requestLeave(() => { void revokeSession() })}/>
    <NavigationBody key={organizationId ?? 'global'} organizationId={organizationId} scopedRoute={scopedRoute}
      scopedIntent={!!routeMatch} epoch={epoch} userId={user.id} onScope={onScope}
      desktopExpanded={desktopExpanded} onDesktopExpandedChange={setDesktopExpanded}
      editor={{ onStatusChange: setStatus, requestLeave: guard.requestLeave, clearLeave: guard.cancelLeave, afterSave }}/>
    <FormLeaveConfirmation guard={guard} isDark={resolvedTheme === 'dark'}/>
    <Toaster/>
  </div>
}
