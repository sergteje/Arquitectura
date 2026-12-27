import { useState, type FormEvent } from 'react'
import { Button } from '@/components/ui/button'
import { t, useUiLocale } from '@/lib/uiText'
import { organizationAdministrationApi as api, type OrganizationRole } from '@/services/organizationAdministrationApi'
import { useOrganizationQuery, useOrganizationScope } from '../organizationScope'
import { ActionFeedback, QueryFeedback } from './AdminFeedback'
import { RoleChoices } from './RoleChoices'
import { useAdminAction, type InvalidateAdminProjection } from './useAdminAction'

export function MemberEditor({ roles, rolesReady, onAccessChanged, invalidate }: {
  roles: readonly OrganizationRole[]; rolesReady: boolean; onAccessChanged: () => void; invalidate: InvalidateAdminProjection
}) {
  const scope = useOrganizationScope()
  useUiLocale()
  const action = useAdminAction()
  const query = useOrganizationQuery(['members'], (_, signal) => api.members(scope.organizationId, scope.sessionEpoch, signal), { refetchOnMount: 'always' })
  const available = query.isFetchedAfterMount && !query.isError && query.data?.ok === true
  const members = available && query.data?.ok ? query.data.value : []
  const ready = rolesReady && available && !query.isFetching
  const [editing, setEditing] = useState<number | null>(null)
  const [isActive, setActive] = useState(true)
  const [selected, setSelected] = useState<string[]>([])
  const allowed = (roleIds: readonly string[]) => roleIds.every(id =>
    roles.find(role => role.roleId === id)?.permissions.every(code => scope.permissions.includes(code)) === true)
  const member = members.find(row => row.userId === editing)
  async function save(event: FormEvent) {
    event.preventDefault()
    if (!ready || !member || !allowed(member.roleIds)) return
    await action.execute(signal => api.setMember(scope.organizationId, scope.sessionEpoch, signal, member.userId, isActive, isActive ? selected : []),
      () => { setEditing(null); onAccessChanged() }, invalidate, onAccessChanged)
  }
  return <section className="space-y-3" aria-label={t('organization.adminMembers')}>
    <h3 className="font-medium">{t('organization.adminMembers')}</h3>
    <QueryFeedback query={query} />
    {available && members.length === 0 && <p className="text-sm">{t('organization.adminNoMembers')}</p>}
    <ul className="space-y-2">
      {members.map(row => <li key={row.userId} className="rounded border p-2 flex flex-wrap items-start justify-between gap-2">
        <div>
          <p className="font-medium">{t('organization.adminMemberId', { id: row.userId })}</p>
          <p className="text-xs text-muted-foreground">{row.isActive ? t('organization.adminActive') : t('organization.adminInactive')}</p>
          <p className="text-xs">{row.roleIds.map(id => roles.find(role => role.roleId === id)?.name ?? id).join(' · ') || t('organization.adminNoRoles')}</p>
        </div>
        <Button type="button" size="sm" variant="outline" disabled={!allowed(row.roleIds) || !ready || action.pending}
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
        <Button type="submit" disabled={!ready || action.pending}>{t('organization.adminSaveMember')}</Button>
        <Button type="button" variant="outline" disabled={action.pending} onClick={() => setEditing(null)}>{t('common.cancel')}</Button>
      </div>
    </form>}
    <ActionFeedback notice={action.notice} />
  </section>
}
