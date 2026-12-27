import { useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
import { t, useUiLocale } from '@/lib/uiText'
import { organizationAdministrationApi as api } from '@/services/organizationAdministrationApi'
import { organizationQueryFilters, useOrganizationQuery, useOrganizationScope } from './organizationScope'
import { QueryFeedback } from './admin/AdminFeedback'
import { InvitationEditor } from './admin/InvitationEditor'
import { MemberEditor } from './admin/MemberEditor'
import { RoleEditor } from './admin/RoleEditor'

function AdminPanel({ onAccessChanged }: { onAccessChanged: () => void }) {
  const scope = useOrganizationScope()
  const client = useQueryClient()
  const rolesQuery = useOrganizationQuery(['roles'], (_, signal) => api.roles(scope.organizationId, scope.sessionEpoch, signal))
  const canManageRoles = scope.permissions.includes('organizations.roles.manage')
  const canManageMembers = scope.permissions.includes('organizations.members.manage')
  const roles = rolesQuery.data?.ok ? rolesQuery.data.value : []
  function refresh() {
    void client.invalidateQueries(organizationQueryFilters(scope, ['roles']))
    void client.invalidateQueries(organizationQueryFilters(scope, ['members']))
    void client.invalidateQueries(organizationQueryFilters(scope, ['invitations']))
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
