import { useState, type FormEvent } from 'react'
import { PendingButton } from '@/components/ui/pending-button'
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
  return <section className="min-w-0 space-y-4 rounded-lg border bg-card p-4" aria-label={t('organization.adminMembers')}>
    <h3 className="text-base font-semibold">{t('organization.adminMembers')}</h3>
    <QueryFeedback query={query} />
    {available && members.length === 0 && <p className="rounded-md bg-muted p-3 text-sm text-muted-foreground">{t('organization.adminNoMembers')}</p>}
    <ul className="divide-y border-t">
      {members.map(row => <li key={row.userId} className="flex min-w-0 flex-col gap-3 py-3 sm:flex-row sm:items-start sm:justify-between">
        <div className="min-w-0">
          <p className="break-words font-medium">{t('organization.adminMemberId', { id: row.userId })}</p>
          <p className={row.isActive ? 'text-sm text-success' : 'text-sm text-muted-foreground'}>{row.isActive ? t('organization.adminActive') : t('organization.adminInactive')}</p>
          <p className="break-words text-[0.8125rem] text-muted-foreground">{row.roleIds.map(id => roles.find(role => role.roleId === id)?.name ?? id).join(' · ') || t('organization.adminNoRoles')}</p>
        </div>
        <Button type="button" size="sm" variant="outline" className="shrink-0 max-sm:min-h-11" disabled={!allowed(row.roleIds) || !ready || action.pending}
          aria-label={t('organization.adminEditMember', { id: row.userId })}
          onClick={() => { action.clearNotice(); setEditing(row.userId); setActive(row.isActive); setSelected(row.roleIds) }}>
          {t('common.edit')}
        </Button>
      </li>)}
    </ul>
    {member && allowed(member.roleIds) && <form className="min-w-0 space-y-3 border-t pt-4" onSubmit={save}>
      <h4 className="font-medium text-sm">{t('organization.adminEditMember', { id: member.userId })}</h4>
      <label className="flex min-h-9 items-center gap-2 rounded-md bg-muted p-2 text-sm max-sm:min-h-11">
        <input type="checkbox" className="size-4 shrink-0 accent-primary focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2" checked={isActive} disabled={action.pending}
          onChange={event => { setActive(event.target.checked); if (!event.target.checked) setSelected([]) }} />
        {t('organization.adminMembershipActive')}
      </label>
      <RoleChoices roles={roles} selected={selected} disabled={!isActive || action.pending} label={t('organization.adminMemberRoles')} onChange={setSelected} />
      <div className="flex flex-col gap-2 sm:flex-row sm:flex-wrap">
        <PendingButton type="submit" pending={action.pending} disabled={!ready} className="h-auto whitespace-normal max-sm:min-h-11">{t('organization.adminSaveMember')}</PendingButton>
        <Button type="button" variant="outline" disabled={action.pending} className="max-sm:min-h-11" onClick={() => setEditing(null)}>{t('common.cancel')}</Button>
      </div>
    </form>}
    <ActionFeedback notice={action.notice} />
  </section>
}
