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
import type { InvalidateAdminProjection } from './admin/useAdminAction'

function AdminPanel({ onAccessChanged }: { onAccessChanged: () => void }) {
  const scope = useOrganizationScope()
  const client = useQueryClient()
  const rolesQuery = useOrganizationQuery(['roles'], (_, signal) => api.roles(scope.organizationId, scope.sessionEpoch, signal), { refetchOnMount: 'always' })
  const canManageRoles = scope.permissions.includes('organizations.roles.manage')
  const canManageMembers = scope.permissions.includes('organizations.members.manage')
  const rolesAvailable = rolesQuery.isFetchedAfterMount && !rolesQuery.isError && rolesQuery.data?.ok === true
  const roles = rolesAvailable && rolesQuery.data?.ok ? rolesQuery.data.value : []
  const rolesReady = rolesAvailable && !rolesQuery.isFetching
  const invalidate: InvalidateAdminProjection = refetchType => {
    if (!scope.isCurrent()) return
    for (const resource of ['roles', 'members', 'invitations']) {
      void client.invalidateQueries({ ...organizationQueryFilters(scope, [resource]), refetchType })
    }
  }
  return <div className="grid gap-4">
    <QueryFeedback query={rolesQuery} />
    {rolesAvailable && <>
      {canManageRoles && <RoleEditor roles={roles} ready={rolesReady} onAccessChanged={onAccessChanged} invalidate={invalidate} />}
      {canManageMembers && <MemberEditor roles={roles} rolesReady={rolesReady} onAccessChanged={onAccessChanged} invalidate={invalidate} />}
      {canManageMembers && <InvitationEditor roles={roles} rolesReady={rolesReady} />}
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
