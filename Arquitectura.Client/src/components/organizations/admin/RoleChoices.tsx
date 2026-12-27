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
