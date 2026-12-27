import { useId, useRef, useState, type FormEvent } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
import { t, useUiLocale } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import { organizationPermissionLabel } from '@/lib/organizationPermissionLabels'
import {
  organizationAdministrationApi as api, parseUserIdText, type IssuedInvitation, type OrganizationRole,
} from '@/services/organizationAdministrationApi'
import type { OrganizationFailure, OrganizationResult } from '@/services/organizationsApi'
import { organizationQueryKey, runInOrganization, useOrganizationQuery, useOrganizationScope } from './organizationScope'

type ActionNotice = OrganizationFailure | 'saved' | 'unconfirmed' | null

function ActionFeedback({ notice }: { notice: ActionNotice }) {
  useUiLocale()
  if (notice === 'saved') return <p role="status">{t('organization.adminSaved')}</p>
  if (notice === 'unconfirmed') return <p role="alert">{t('organization.adminUnconfirmed')}</p>
  if (notice) return <p role="alert">{problemMessage(notice.error, t('organization.adminFailed'))}</p>
  return null
}

function QueryFeedback<T>({ query }: { query: { isPending: boolean; isError: boolean; data?: OrganizationResult<T> } }) {
  useUiLocale()
  if (query.isPending) return <p role="status">{t('organization.loading')}</p>
  if (query.isError) return <p role="alert">{t('organization.adminLoadFailed')}</p>
  if (query.data?.ok === false) return <p role="alert">{problemMessage(query.data.error, t('organization.adminLoadFailed'))}</p>
  return null
}

function useScopedAction() {
  const scope = useOrganizationScope()
  const busy = useRef(false)
  const [pending, setPending] = useState(false)
  const [notice, setNotice] = useState<ActionNotice>(null)
  async function execute<T>(operation: (signal: AbortSignal) => Promise<OrganizationResult<T>>): Promise<T | undefined> {
    if (busy.current || !scope.isCurrent()) return undefined
    busy.current = true
    setPending(true)
    setNotice(null)
    try {
      const result = await runInOrganization(scope, operation)
      if (!scope.isCurrent()) return undefined
      if (!result.ok) { setNotice(result); return undefined }
      setNotice('saved')
      return result.value
    } catch {
      if (scope.isCurrent()) setNotice('unconfirmed')
      return undefined
    } finally {
      busy.current = false
      if (scope.isCurrent()) setPending(false)
    }
  }
  return { execute, pending, notice, clearNotice: () => setNotice(null) }
}

function PermissionChoices({ values, selected, disabled, onChange }: {
  values: readonly string[]
  selected: readonly string[]
  disabled: boolean
  onChange: (codes: string[]) => void
}) {
  useUiLocale()
  const prefix = useId()
  return <fieldset disabled={disabled} className="space-y-1">
    <legend className="font-medium text-sm">{t('organization.adminRolePermissions')}</legend>
    {values.length === 0 && <p className="text-xs">{t('organization.noPermissions')}</p>}
    {values.map((code, index) => {
      const description = organizationPermissionLabel(code)
      const descriptionId = `${prefix}-${index}`
      return <label key={code} className="flex items-center gap-2 text-sm">
        <input type="checkbox" checked={selected.includes(code)} aria-label={code} aria-describedby={description ? descriptionId : undefined}
          onChange={event => onChange(event.target.checked ? [...selected, code] : selected.filter(item => item !== code))} />
        <span className="flex flex-wrap gap-x-2 items-baseline">
          {description && <span id={descriptionId}>{description}</span>}
          <code className="text-xs text-muted-foreground">{code}</code>
        </span>
      </label>
    })}
  </fieldset>
}

function RoleChoices({ roles, selected, disabled, label, onChange }: {
  roles: readonly OrganizationRole[]
  selected: readonly string[]
  disabled: boolean
  label: string
  onChange: (roleIds: string[]) => void
}) {
  const scope = useOrganizationScope()
  useUiLocale()
  return <fieldset disabled={disabled} className="space-y-1">
    <legend className="font-medium text-sm">{label}</legend>
    {roles.length === 0 && <p className="text-sm">{t('organization.adminNoRoles')}</p>}
    {roles.map(role => {
      const allowed = role.permissions.every(code => scope.permissions.includes(code))
      return <label key={role.roleId} className="flex items-center gap-2 text-sm">
        <input type="checkbox" checked={selected.includes(role.roleId)} disabled={!allowed}
          onChange={event => onChange(event.target.checked ? [...selected, role.roleId] : selected.filter(id => id !== role.roleId))} />
        {role.name}{!allowed && <span className="text-xs text-muted-foreground">({t('organization.adminRoleRestricted')})</span>}
      </label>
    })}
  </fieldset>
}

function RoleEditor({ roles, refresh }: { roles: readonly OrganizationRole[]; refresh: () => void }) {
  const scope = useOrganizationScope()
  useUiLocale()
  const action = useScopedAction()
  const formId = useId()
  const [editing, setEditing] = useState<string | null>(null)
  const [name, setName] = useState('')
  const [permissions, setPermissions] = useState<string[]>([])

  function clear() { setEditing(null); setName(''); setPermissions([]) }
  async function save(event: FormEvent) {
    event.preventDefault()
    if (!name.trim()) return
    const saved = await action.execute(signal => api.setRole(scope.organizationId, scope.sessionEpoch, signal, editing, name, permissions))
    if (saved !== undefined && scope.isCurrent()) { clear(); refresh() }
  }
  return <section className="space-y-3" aria-label={t('organization.adminRoles')}>
    <h3 className="font-medium">{t('organization.adminRoles')}</h3>
    {roles.length === 0 && <p className="text-sm">{t('organization.adminNoRoles')}</p>}
    <ul className="space-y-2">
      {roles.map(role => {
        const allowed = role.permissions.every(code => scope.permissions.includes(code))
        return <li key={role.roleId} className="rounded border p-2 flex flex-wrap items-start justify-between gap-2">
          <div><p className="font-medium">{role.name}</p>
            <p className="text-xs text-muted-foreground break-words">{role.permissions.map(code => { const label = organizationPermissionLabel(code); return label ? `${label} (${code})` : code }).join(' · ') || t('organization.noPermissions')}</p></div>
          <Button type="button" size="sm" variant="outline" disabled={!allowed || action.pending}
            aria-label={t('organization.adminEditRole', { name: role.name })}
            onClick={() => { action.clearNotice(); setEditing(role.roleId); setName(role.name); setPermissions(role.permissions) }}>
            {t('common.edit')}
          </Button>
        </li>
      })}
    </ul>
    <form onSubmit={save} className="space-y-2 rounded border p-3">
      <h4 className="font-medium text-sm">{editing ? t('organization.adminEditRoleTitle') : t('organization.adminNewRole')}</h4>
      <label htmlFor={formId} className="text-sm">{t('organization.adminRoleName')}</label>
      <input id={formId} className="block w-full rounded border bg-background p-2" maxLength={100}
        value={name} disabled={action.pending} onChange={event => setName(event.target.value)} />
      <PermissionChoices values={scope.permissions} selected={permissions} disabled={action.pending} onChange={setPermissions} />
      <div className="flex gap-2">
        <Button type="submit" disabled={action.pending || !name.trim()}>{editing ? t('organization.adminSaveRole') : t('organization.adminCreateRole')}</Button>
        {editing && <Button type="button" variant="outline" disabled={action.pending} onClick={clear}>{t('common.cancel')}</Button>}
      </div>
      <ActionFeedback notice={action.notice} />
    </form>
  </section>
}

function MemberEditor({ roles, refresh }: { roles: readonly OrganizationRole[]; refresh: () => void }) {
  const scope = useOrganizationScope()
  useUiLocale()
  const action = useScopedAction()
  const query = useOrganizationQuery(['members'], (_, signal) => api.members(scope.organizationId, scope.sessionEpoch, signal))
  const members = query.data?.ok ? query.data.value : []
  const [editing, setEditing] = useState<number | null>(null)
  const [isActive, setActive] = useState(true)
  const [selected, setSelected] = useState<string[]>([])
  const allowed = (roleIds: readonly string[]) => roleIds.every(id =>
    roles.find(role => role.roleId === id)?.permissions.every(code => scope.permissions.includes(code)) === true)
  const member = members.find(row => row.userId === editing)
  async function save(event: FormEvent) {
    event.preventDefault()
    if (!member || !allowed(member.roleIds)) return
    const result = await action.execute(signal => api.setMember(scope.organizationId, scope.sessionEpoch, signal, member.userId, isActive, isActive ? selected : []))
    if (result !== undefined && scope.isCurrent()) { setEditing(null); refresh() }
  }
  return <section className="space-y-3" aria-label={t('organization.adminMembers')}>
    <h3 className="font-medium">{t('organization.adminMembers')}</h3>
    <QueryFeedback query={query} />
    {query.data?.ok && members.length === 0 && <p className="text-sm">{t('organization.adminNoMembers')}</p>}
    <ul className="space-y-2">
      {members.map(row => <li key={row.userId} className="rounded border p-2 flex flex-wrap items-start justify-between gap-2">
        <div>
          <p className="font-medium">{t('organization.adminMemberId', { id: row.userId })}</p>
          <p className="text-xs text-muted-foreground">{row.isActive ? t('organization.adminActive') : t('organization.adminInactive')}</p>
          <p className="text-xs">{row.roleIds.map(id => roles.find(role => role.roleId === id)?.name ?? id).join(' · ') || t('organization.adminNoRoles')}</p>
        </div>
        <Button type="button" size="sm" variant="outline" disabled={!allowed(row.roleIds) || action.pending}
          aria-label={t('organization.adminEditMember', { id: row.userId })}
          onClick={() => { action.clearNotice(); setEditing(row.userId); setActive(row.isActive); setSelected(row.roleIds) }}>
          {t('common.edit')}
        </Button>
      </li>)}
    </ul>
    {member && allowed(member.roleIds) && <form className="space-y-2 border rounded p-3" onSubmit={save}>
      <h4 className="font-medium text-sm">{t('organization.adminEditMember', { id: member.userId })}</h4>
      <label className="flex gap-2 items-center text-sm">
        <input type="checkbox" checked={isActive} disabled={action.pending}
          onChange={event => { setActive(event.target.checked); if (!event.target.checked) setSelected([]) }} />
        {t('organization.adminMembershipActive')}
      </label>
      <RoleChoices roles={roles} selected={selected} disabled={!isActive || action.pending} label={t('organization.adminMemberRoles')} onChange={setSelected} />
      <div className="flex gap-2">
        <Button type="submit" disabled={action.pending}>{t('organization.adminSaveMember')}</Button>
        <Button type="button" variant="outline" disabled={action.pending} onClick={() => setEditing(null)}>{t('common.cancel')}</Button>
      </div>
    </form>}
    <ActionFeedback notice={action.notice} />
  </section>
}

function InvitationEditor({ roles }: { roles: readonly OrganizationRole[] }) {
  const scope = useOrganizationScope()
  const locale = useUiLocale()
  const client = useQueryClient()
  const issueAction = useScopedAction()
  const revokeAction = useScopedAction()
  const [target, setTarget] = useState('')
  const [selected, setSelected] = useState<string[]>([])
  // The token is strictly component-local, never returned as query/mutation-cache data.
  const [secret, setSecret] = useState<IssuedInvitation | null>(null)
  const [copyState, setCopyState] = useState<'copied' | 'failed' | null>(null)
  const query = useOrganizationQuery(['invitations'], (_, signal) => api.invitations(scope.organizationId, scope.sessionEpoch, signal))
  const invitations = query.data?.ok ? query.data.value : []
  const date = (value: string) => new Intl.DateTimeFormat(locale, { dateStyle: 'short', timeStyle: 'short' }).format(new Date(value))
  function refresh() { void client.invalidateQueries({ queryKey: organizationQueryKey(scope, ['invitations']) }) }

  async function issue(event: FormEvent) {
    event.preventDefault()
    const userId = parseUserIdText(target)
    if (!userId || userId === scope.userId || secret) return
    setCopyState(null)
    const invitation = await issueAction.execute(signal => api.issue(scope.organizationId, scope.sessionEpoch, signal, userId, selected))
    if (!scope.isCurrent()) return
    if (invitation) { setSecret(invitation); setTarget(''); setSelected([]) }
    // A transport failure may have committed; refresh metadata, never automatically mint again.
    refresh()
  }
  async function copy() {
    if (!secret || !scope.isCurrent()) return
    try {
      await navigator.clipboard.writeText(secret.token)
      if (scope.isCurrent()) setCopyState('copied')
    } catch { if (scope.isCurrent()) setCopyState('failed') }
  }
  async function revoke(id: string) {
    await revokeAction.execute(signal => api.revoke(scope.organizationId, scope.sessionEpoch, signal, id))
    if (scope.isCurrent()) refresh()
  }
  return <section className="space-y-3" aria-label={t('organization.adminInvitations')}>
    <h3 className="font-medium">{t('organization.adminInvitations')}</h3>
    <p className="text-xs text-muted-foreground">{t('organization.adminInvitationHint')}</p>
    <form className="space-y-2 rounded border p-3" onSubmit={issue}>
      <label className="block text-sm">
        {t('organization.adminTargetId')}
        <input className="block w-full rounded border bg-background p-2" value={target} inputMode="numeric"
          disabled={issueAction.pending || secret !== null} onChange={event => setTarget(event.target.value)} />
      </label>
      <RoleChoices roles={roles} selected={selected} disabled={issueAction.pending || secret !== null}
        label={t('organization.adminInvitationRoles')} onChange={setSelected} />
      <Button type="submit" disabled={issueAction.pending || secret !== null || !parseUserIdText(target) || parseUserIdText(target) === scope.userId}>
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
    {query.data?.ok && invitations.length === 0 && <p className="text-sm">{t('organization.adminNoInvitations')}</p>}
    <ul className="space-y-2">
      {invitations.map(invitation => <li key={invitation.invitationId} className="flex flex-wrap justify-between rounded border p-2 gap-2">
        <div><p className="font-medium">{t('organization.adminMemberId', { id: invitation.targetUserId })}</p>
          <p className="text-xs">{t(`organization.invitationState.${invitation.state}`)} · {date(invitation.expiresAtUtc)}</p>
          <p className="text-xs">{invitation.roleIds.map(id => roles.find(role => role.roleId === id)?.name ?? id).join(' · ') || t('organization.adminNoRoles')}</p></div>
        {invitation.state === 'pending' && <Button type="button" variant="outline" size="sm" disabled={revokeAction.pending}
          aria-label={t('organization.adminRevokeFor', { id: invitation.targetUserId })}
          onClick={() => { void revoke(invitation.invitationId) }}>{t('organization.adminRevokeInvitation')}</Button>}
      </li>)}
    </ul>
    <ActionFeedback notice={revokeAction.notice} />
  </section>
}

function AdminPanel({ onAccessChanged }: { onAccessChanged: () => void }) {
  const scope = useOrganizationScope()
  const client = useQueryClient()
  const rolesQuery = useOrganizationQuery(['roles'], (_, signal) => api.roles(scope.organizationId, scope.sessionEpoch, signal))
  const canManageRoles = scope.permissions.includes('organizations.roles.manage')
  const canManageMembers = scope.permissions.includes('organizations.members.manage')
  const roles = rolesQuery.data?.ok ? rolesQuery.data.value : []
  function refresh() {
    void client.invalidateQueries({ queryKey: organizationQueryKey(scope, ['roles']) })
    void client.invalidateQueries({ queryKey: organizationQueryKey(scope, ['members']) })
    void client.invalidateQueries({ queryKey: organizationQueryKey(scope, ['invitations']) })
    onAccessChanged()
  }
  return <div className="grid gap-4">
    <QueryFeedback query={rolesQuery} />
    {rolesQuery.data?.ok && <>
      {canManageRoles && <RoleEditor roles={roles} refresh={refresh} />}
      {canManageMembers && <MemberEditor roles={roles} refresh={refresh} />}
      {canManageMembers && <InvitationEditor roles={roles} />}
    </>}
  </div>
}

export function OrganizationAdmin({ onAccessChanged, defaultOpen = false }: { onAccessChanged: () => void; defaultOpen?: boolean }) {
  useUiLocale()
  const scope = useOrganizationScope()
  const [open, setOpen] = useState(defaultOpen)
  if (!scope.permissions.includes('organizations.roles.manage') && !scope.permissions.includes('organizations.members.manage')) return null
  return <section className="space-y-3 border-t pt-3">
    <Button type="button" variant="outline" aria-expanded={open} onClick={() => setOpen(value => !value)}>
      {t('organization.adminTitle')}
    </Button>
    {open && <AdminPanel onAccessChanged={onAccessChanged} />}
  </section>
}
