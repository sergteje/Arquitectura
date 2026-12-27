import { useState, type FormEvent } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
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
  return <section className="space-y-3" aria-label={t('organization.adminInvitations')}>
    <h3 className="font-medium">{t('organization.adminInvitations')}</h3>
    <p className="text-xs text-muted-foreground">{t('organization.adminInvitationHint')}</p>
    <form className="space-y-2 rounded border p-3" onSubmit={issue}>
      <TextField label={t('organization.adminTargetId')} value={target} inputMode="numeric"
        disabled={!ready || issueAction.pending || secret !== null} onChange={event => setTarget(event.target.value)} />
      <RoleChoices roles={roles} selected={selected} disabled={!ready || issueAction.pending || secret !== null}
        label={t('organization.adminInvitationRoles')} onChange={setSelected} />
      <Button type="submit" disabled={!ready || issueAction.pending || secret !== null || !parseUserIdText(target) || parseUserIdText(target) === scope.userId}>
        {t('organization.adminIssueInvitation')}
      </Button>
    </form>
    <ActionFeedback notice={issueAction.notice} />
    {secret && <aside className="rounded border p-3 space-y-2" aria-label={t('organization.adminOneTimeToken')}>
      <p className="font-medium">{t('organization.adminTokenOnce')}</p>
      <p className="text-sm">{t('organization.identifier', { id: secret.organizationId })} · {date(secret.expiresAtUtc)}</p>
      <label className="block text-sm">
        {t('organization.adminOneTimeToken')}
        <input className="block w-full rounded border bg-background p-2" type="password" autoComplete="off"
          readOnly ref={input => {
            if (!input) return
            // Keep the secret in the masked DOM property, not serialized HTML attributes.
            input.value = secret.token
            return () => { input.value = '' }
          }} />
      </label>
      <div className="flex gap-2">
        <Button type="button" onClick={() => { void copy() }}>{t('organization.adminCopyToken')}</Button>
        <Button type="button" variant="outline" onClick={() => { setSecret(null); setCopyState(null) }}>{t('organization.adminCloseToken')}</Button>
      </div>
      {copyState === 'copied' && <p role="status">{t('organization.adminTokenCopied')}</p>}
      {copyState === 'failed' && <p role="alert">{t('organization.adminCopyFailed')}</p>}
    </aside>}
    <QueryFeedback query={query} />
    {available && invitations.length === 0 && <p className="text-sm">{t('organization.adminNoInvitations')}</p>}
    <ul className="space-y-2">
      {invitations.map(invitation => <li key={invitation.invitationId} className="flex flex-wrap justify-between rounded border p-2 gap-2">
        <div><p className="font-medium">{t('organization.adminMemberId', { id: invitation.targetUserId })}</p>
          <p className="text-xs">{t(`organization.invitationState.${invitation.state}`)} · {date(invitation.expiresAtUtc)}</p>
          <p className="text-xs">{invitation.roleIds.map(id => roles.find(role => role.roleId === id)?.name ?? id).join(' · ') || t('organization.adminNoRoles')}</p></div>
        {invitation.state === 'pending' && <Button type="button" variant="outline" size="sm" disabled={!ready || revokeAction.pending}
          aria-label={t('organization.adminRevokeFor', { id: invitation.targetUserId })}
          onClick={() => { void revoke(invitation.invitationId) }}>{t('organization.adminRevokeInvitation')}</Button>}
      </li>)}
    </ul>
    <ActionFeedback notice={revokeAction.notice} />
  </section>
}
