import { useId, useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
import { t, useUiLocale } from '@/lib/uiText'
import { isCurrentSession, useAuthStore } from '@/stores/authStore'
import { organizationsApi, organizationFailure, type OrganizationId } from '@/services/organizationsApi'
import { OrganizationScopeBoundary } from './OrganizationScopeBoundary'
import { OrganizationInvitationAcceptance } from './OrganizationInvitationAcceptance'
import { WorkContextPanel } from './WorkContextPanel'
import { OrganizationAdmin } from './OrganizationAdmin'
import { useOrganizationScope } from './organizationScope'

interface Selection {
  id: OrganizationId
  revision: number
  cancel: AbortController
}
const refreshInterval = 30_000
type AccessFailure = { status?: number; code?: string; kind?: string }
function failureText(error?: AccessFailure, fallback = t('organization.unavailable')) {
  if (error?.status === 401 || error?.code === 'AUTH_REQUIRED') return t('organization.sessionRequired')
  if (error?.status === 403 || error?.code === 'ORGANIZATION_FORBIDDEN') return t('organization.denied')
  if (error?.kind === 'invalidResponse') return t('organization.invalidResponse')
  return fallback
}

function VerifiedSummary() {
  useUiLocale()
  const scope = useOrganizationScope()
  return <section aria-label={t('organization.verified')} className="space-y-2">
    <p role="status" className="font-medium">{t('organization.verified')}</p>
    <p className="text-sm">{t('organization.identifier', { id: scope.organizationId })}</p>
    <p className="text-sm font-medium">{t('organization.permissions')}</p>
    {scope.permissions.length === 0
      ? <p className="text-sm">{t('organization.noPermissions')}</p>
      : <ul className="flex flex-wrap gap-2" aria-label={t('organization.permissions')}>
        {scope.permissions.map(code => <li key={code} className="rounded border px-2 py-1 text-xs">{code}</li>)}
      </ul>}
  </section>
}

interface WorkspaceProps {
  /** Optional future organization-scoped content, mounted only in a verified scope boundary. */
  children?: ReactNode
  requestLeave?: (action:()=>void)=>void
}

function OrganizationSessionWorkspace({ epoch, userId, children, requestLeave }: WorkspaceProps & { epoch: number; userId: number }) {
  useUiLocale()
  const id = useId()
  const generation = useRef(0)
  const [selection, setSelection] = useState<Selection | null>(null)
  const [accessFailure, setAccessFailure] = useState<AccessFailure | null>(null)
  const memberships = useQuery({
    queryKey: ['organizationMemberships', epoch, userId],
    queryFn: ({ signal }) => organizationsApi.memberships(epoch, signal),
    staleTime: 0,
    refetchInterval: refreshInterval,
    refetchOnWindowFocus: 'always',
    refetchOnReconnect: 'always',
    retry: false,
  })
  const membershipList = memberships.data?.ok ? memberships.data.value : []
  const membershipFailed = memberships.isError || memberships.data?.ok === false
  const membership = !membershipFailed ? membershipList.find(item => item.organizationId === selection?.id) : undefined

  const resolution = useQuery({
    queryKey: ['organizationContext', epoch, userId, selection?.id, selection?.revision],
    enabled: Boolean(selection && membership && !selection.cancel.signal.aborted),
    staleTime: 0,
    refetchInterval: refreshInterval,
    refetchOnWindowFocus: 'always',
    refetchOnReconnect: 'always',
    retry: false,
    queryFn: ({ signal }) => {
      if (!selection || !membership) return organizationFailure('invalidRequest')
      return organizationsApi.resolve(selection.id, epoch, AbortSignal.any([signal, selection.cancel.signal]))
    },
  })

  function select(value: string) {
    // No implicit admission: selecting arbitrary/stale DOM values cannot produce a scope.
    if (!isCurrentSession(epoch) || membershipFailed) return
    const selected = membershipList.find(item => item.organizationId === value)
    selection?.cancel.abort()
    setAccessFailure(null)
    setSelection(selected ? { id: selected.organizationId, revision: ++generation.current, cancel: new AbortController() } : null)
  }

  function refresh() {
    void memberships.refetch()
    if (selection && membership && !selection.cancel.signal.aborted) void resolution.refetch()
  }

  // A removed membership or rejected resolution invalidates the lease; it must
  // never become active again automatically if the membership reappears.
  const rejected = Boolean(selection && !memberships.isPending && (!membership || resolution.isError || resolution.data?.ok === false))
  useLayoutEffect(() => {
    if (rejected) selection?.cancel.abort()
  }, [rejected, selection])

  function invalidateAccess(error?: AccessFailure) {
    if (!selection || selection.cancel.signal.aborted || !isCurrentSession(epoch)) return
    selection.cancel.abort()
    setSelection(null)
    setAccessFailure(error ?? { status: 403 })
    void memberships.refetch()
  }

  const context = selection && membership && !resolution.isError && !selection.cancel.signal.aborted && resolution.data?.ok
    ? resolution.data.value : undefined

  return <section className="rounded-lg border bg-card p-4 text-card-foreground space-y-3" aria-labelledby={id + '-title'}>
    <h2 id={id + '-title'} className="font-semibold">{t('organization.title')}</h2>
    <p className="text-sm text-muted-foreground">{t('organization.description')}</p>
    <div className="flex flex-wrap items-end gap-3">
      <div className="flex flex-col gap-1">
        <label htmlFor={id} className="text-sm font-medium">{t('organization.select')}</label>
        <select id={id} className="rounded-md border bg-background px-3 py-2 text-sm text-foreground"
          value={rejected || selection?.cancel.signal.aborted ? '' : membership?.organizationId ?? ''} disabled={memberships.isPending || membershipFailed}
          onChange={event => {const value=event.target.value; if(requestLeave)requestLeave(()=>select(value));else select(value)}}>
          <option value="">{t('organization.noneSelected')}</option>
          {!membershipFailed && membershipList.map(item =>
            <option key={item.organizationId} value={item.organizationId}>{item.name}</option>)}
        </select>
      </div>
      <Button type="button" variant="outline" onClick={refresh} disabled={memberships.isFetching || resolution.isFetching}>
        {t('organization.refresh')}
      </Button>
    </div>
    {memberships.isPending && <p role="status">{t('organization.loading')}</p>}
    {membershipFailed && <p role="alert">{failureText(memberships.data?.ok === false ? memberships.data.error : undefined, t('organization.loadFailed'))}</p>}
    {!membershipFailed && !memberships.isPending && membershipList.length === 0 && <p role="status">{t('organization.noMemberships')}</p>}
    {(rejected || accessFailure || selection?.cancel.signal.aborted) &&
      <p role="alert">{failureText(accessFailure ?? (resolution.data?.ok === false ? resolution.data.error : undefined))}</p>}
    {selection && membership && resolution.isPending && !context && <p role="status">{t('organization.verifying')}</p>}
    {context && selection && <OrganizationScopeBoundary context={context}
      epoch={epoch} userId={userId} revision={selection.revision} selectionSignal={selection.cancel.signal} onAccessDenied={invalidateAccess}>
      <VerifiedSummary />
      <OrganizationAdmin onAccessChanged={refresh} />
      <WorkContextPanel />
      {children}
    </OrganizationScopeBoundary>}
    <OrganizationInvitationAcceptance epoch={epoch} userId={userId} onRefreshMemberships={() => {
      if (!isCurrentSession(epoch)) return
      selection?.cancel.abort()
      setSelection(null)
      setAccessFailure(null)
      void memberships.refetch()
    }} />
  </section>
}

/** The active selection lives only in this tab/session; no organization selected on registration or login. */
export function OrganizationWorkspace(props: WorkspaceProps) {
  const epoch = useAuthStore(state => state.sessionEpoch)
  const user = useAuthStore(state => state.user)
  const authenticated = useAuthStore(state => state.isAuthenticated)
  if (!authenticated || !user) return null
  return <OrganizationSessionWorkspace key={epoch} {...props} epoch={epoch} userId={user.id} />
}
