import { t, useUiLocale } from '@/lib/uiText'
import type { OrganizationRole } from '@/services/organizationAdministrationApi'
import { useOrganizationScope } from '../organizationScope'

export function RoleChoices({ roles, selected, disabled, label, onChange }: {
  roles: readonly OrganizationRole[]
  selected: readonly string[]
  disabled: boolean
  label: string
  onChange: (roleIds: string[]) => void
}) {
  const scope = useOrganizationScope()
  useUiLocale()
  return <fieldset disabled={disabled} className="grid min-w-0 gap-1 lg:grid-cols-2">
    <legend className="mb-1 text-sm font-medium">{label}</legend>
    {roles.length === 0 && <p className="text-sm text-muted-foreground">{t('organization.adminNoRoles')}</p>}
    {roles.map(role => {
      const allowed = role.permissions.every(code => scope.permissions.includes(code))
      return <label key={role.roleId} className="flex min-h-9 min-w-0 items-center gap-2 rounded-md p-2 text-sm hover:bg-muted max-sm:min-h-11">
        <input type="checkbox" className="size-4 shrink-0 accent-primary focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:opacity-50" checked={selected.includes(role.roleId)} disabled={!allowed}
          onChange={event => onChange(event.target.checked ? [...selected, role.roleId] : selected.filter(id => id !== role.roleId))} />
        <span className="min-w-0 break-words">{role.name}{!allowed && <span className="ml-1 text-xs text-muted-foreground">({t('organization.adminRoleRestricted')})</span>}</span>
      </label>
    })}
  </fieldset>
}
