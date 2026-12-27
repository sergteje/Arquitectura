import { useState, type FormEvent } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
import { PendingButton } from '@/components/ui/pending-button'
import { TextField } from '@/components/ui/fields'
import { t, useUiLocale } from '@/lib/uiText'
import { organizationAdministrationApi as api, parseUserIdText, type IssuedInvitation, type OrganizationRole } from '@/services/organizationAdministrationApi'
import { organizationQueryFilters, useOrganizationQuery, useOrganizationScope } from '../organizationScope'
import { ActionFeedback, QueryFeedback } from './AdminFeedback'
import { RoleChoices } from './RoleChoices'
import { useAdminAction, type InvalidateAdminProjection } from './useAdminAction'

export function InvitationEditor({ roles, rolesReady }: { roles: readonly OrganizationRole[]; rolesReady: boolean }) {
  const scope = useOrganizationScope()
  const locale = useUiLocale()
  const client = useQueryClient()
  const issueAction = useAdminAction()
  const revokeAction = useAdminAction()
  const [target, setTarget] = useState('')
  const [selected, setSelected] = useState<string[]>([])
  // The token is strictly component-local, never returned as query/mutation-cache data.
  const [secret, setSecret] = useState<IssuedInvitation | null>(null)
  const [copyState, setCopyState] = useState<'copied' | 'failed' | null>(null)
  const query = useOrganizationQuery(['invitations'], (_, signal) => api.invitations(scope.organizationId, scope.sessionEpoch, signal), { refetchOnMount: 'always' })
  const available = query.isFetchedAfterMount && !query.isError && query.data?.ok === true
  const invitations = available && query.data?.ok ? query.data.value : []
  const ready = rolesReady && available && !query.isFetching
  const date = (value: string) => new Intl.DateTimeFormat(locale, { dateStyle: 'short', timeStyle: 'short' }).format(new Date(value))
  const invalidate: InvalidateAdminProjection = refetchType => {
    if (scope.isCurrent()) void client.invalidateQueries({ ...organizationQueryFilters(scope, ['invitations']), refetchType })
  }

  async function issue(event: FormEvent) {
    event.preventDefault()
    const userId = parseUserIdText(target)
    if (!ready || !userId || userId === scope.userId || secret) return
    setCopyState(null)
    // A transport failure may have committed; refresh metadata, never automatically mint again.
    await issueAction.execute(signal => api.issue(scope.organizationId, scope.sessionEpoch, signal, userId, selected),
      invitation => { setSecret(invitation); setTarget(''); setSelected([]) }, invalidate)
  }
  async function copy() {
    if (!secret || !scope.isCurrent()) return
    try {
      await navigator.clipboard.writeText(secret.token)
      if (scope.isCurrent()) setCopyState('copied')
    } catch { if (scope.isCurrent()) setCopyState('failed') }
  }
  async function revoke(id: string) {
    if (!ready || !invitations.some(item => item.invitationId === id && item.state === 'pending')) return
    await revokeAction.execute(signal => api.revoke(scope.organizationId, scope.sessionEpoch, signal, id), undefined, invalidate)
  }
  return <section className="min-w-0 space-y-4 rounded-lg border bg-card p-4" aria-label={t('organization.adminInvitations')}>
    <h3 className="text-base font-semibold">{t('organization.adminInvitations')}</h3>
    <p className="text-sm text-muted-foreground">{t('organization.adminInvitationHint')}</p>
    <form className="min-w-0 space-y-3 border-t pt-4" onSubmit={issue}>
      <TextField label={t('organization.adminTargetId')} value={target} inputMode="numeric" className="max-sm:min-h-11"
        disabled={!ready || issueAction.pending || secret !== null} onChange={event => setTarget(event.target.value)} />
      <RoleChoices roles={roles} selected={selected} disabled={!ready || issueAction.pending || secret !== null}
        label={t('organization.adminInvitationRoles')} onChange={setSelected} />
      <PendingButton type="submit" pending={issueAction.pending} disabled={!ready || secret !== null || !parseUserIdText(target) || parseUserIdText(target) === scope.userId}
        className="h-auto whitespace-normal max-sm:min-h-11 max-sm:w-full">
        {t('organization.adminIssueInvitation')}
      </PendingButton>
    </form>
    <ActionFeedback notice={issueAction.notice} />
    {secret && <aside className="min-w-0 space-y-3 rounded-lg bg-warning-muted p-4 text-warning" aria-label={t('organization.adminOneTimeToken')}>
      <p className="font-medium">{t('organization.adminTokenOnce')}</p>
      <p className="break-words text-sm tabular-nums">{t('organization.identifier', { id: secret.organizationId })} · {date(secret.expiresAtUtc)}</p>
      <label className="block min-w-0 space-y-1.5 text-sm font-medium">
        {t('organization.adminOneTimeToken')}
        <input className="block min-w-0 w-full rounded-md border border-input bg-card p-2 text-sm text-card-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 max-sm:min-h-11" type="password" autoComplete="off"
          readOnly ref={input => {
            if (!input) return
            // Keep the secret in the masked DOM property, not serialized HTML attributes.
            input.value = secret.token
            return () => { input.value = '' }
          }} />
      </label>
      <div className="flex flex-col gap-2 sm:flex-row sm:flex-wrap">
        <Button type="button" className="h-auto whitespace-normal max-sm:min-h-11" onClick={() => { void copy() }}>{t('organization.adminCopyToken')}</Button>
        <Button type="button" variant="outline" className="h-auto whitespace-normal max-sm:min-h-11" onClick={() => { setSecret(null); setCopyState(null) }}>{t('organization.adminCloseToken')}</Button>
      </div>
      {copyState === 'copied' && <p role="status" className="rounded-md bg-success-muted p-2 text-sm text-success">{t('organization.adminTokenCopied')}</p>}
      {copyState === 'failed' && <p role="alert" className="rounded-md bg-destructive-muted p-2 text-sm text-destructive">{t('organization.adminCopyFailed')}</p>}
    </aside>}
    <QueryFeedback query={query} />
    {available && invitations.length === 0 && <p className="rounded-md bg-muted p-3 text-sm text-muted-foreground">{t('organization.adminNoInvitations')}</p>}
    <ul className="divide-y border-t">
      {invitations.map(invitation => <li key={invitation.invitationId} className="flex min-w-0 flex-col gap-3 py-3 sm:flex-row sm:items-start sm:justify-between">
        <div className="min-w-0"><p className="break-words font-medium">{t('organization.adminMemberId', { id: invitation.targetUserId })}</p>
          <p className={invitation.state === 'pending' ? 'text-sm text-warning' : invitation.state === 'consumed' ? 'text-sm text-success' : 'text-sm text-muted-foreground'}>{t(`organization.invitationState.${invitation.state}`)} · {date(invitation.expiresAtUtc)}</p>
          <p className="break-words text-[0.8125rem] text-muted-foreground">{invitation.roleIds.map(id => roles.find(role => role.roleId === id)?.name ?? id).join(' · ') || t('organization.adminNoRoles')}</p></div>
        {invitation.state === 'pending' && <Button type="button" variant="outline" size="sm" className="shrink-0 max-sm:min-h-11" disabled={!ready || revokeAction.pending}
          aria-label={t('organization.adminRevokeFor', { id: invitation.targetUserId })}
          onClick={() => { void revoke(invitation.invitationId) }}>{t('organization.adminRevokeInvitation')}</Button>}
      </li>)}
    </ul>
    <ActionFeedback notice={revokeAction.notice} />
  </section>
}
