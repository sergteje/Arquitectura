import { useId, useState, type FormEvent } from 'react'
import { Button } from '@/components/ui/button'
import { TextField } from '@/components/ui/fields'
import { t, useUiLocale } from '@/lib/uiText'
import { organizationPermissionLabel } from '@/lib/organizationPermissionLabels'
import { organizationAdministrationApi as api, type OrganizationRole } from '@/services/organizationAdministrationApi'
import { useOrganizationScope } from '../organizationScope'
import { ActionFeedback } from './AdminFeedback'
import { useAdminAction, type InvalidateAdminProjection } from './useAdminAction'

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

export function RoleEditor({ roles, ready, onAccessChanged, invalidate }: {
  roles: readonly OrganizationRole[]; ready: boolean; onAccessChanged: () => void; invalidate: InvalidateAdminProjection
}) {
  const scope = useOrganizationScope()
  useUiLocale()
  const action = useAdminAction()
  const [editing, setEditing] = useState<string | null>(null)
  const [name, setName] = useState('')
  const [permissions, setPermissions] = useState<string[]>([])

  function clear() { setEditing(null); setName(''); setPermissions([]) }
  async function save(event: FormEvent) {
    event.preventDefault()
    if (!ready || !name.trim()) return
    await action.execute(signal => api.setRole(scope.organizationId, scope.sessionEpoch, signal, editing, name, permissions),
      () => { clear(); onAccessChanged() }, invalidate, onAccessChanged)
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
          <Button type="button" size="sm" variant="outline" disabled={!allowed || !ready || action.pending}
            aria-label={t('organization.adminEditRole', { name: role.name })}
            onClick={() => { action.clearNotice(); setEditing(role.roleId); setName(role.name); setPermissions(role.permissions) }}>
            {t('common.edit')}
          </Button>
        </li>
      })}
    </ul>
    <form onSubmit={save} className="space-y-2 rounded border p-3">
      <h4 className="font-medium text-sm">{editing ? t('organization.adminEditRoleTitle') : t('organization.adminNewRole')}</h4>
      <TextField label={t('organization.adminRoleName')} maxLength={100}
        value={name} disabled={action.pending} onChange={event => setName(event.target.value)} />
      <PermissionChoices values={scope.permissions} selected={permissions} disabled={action.pending} onChange={setPermissions} />
      <div className="flex gap-2">
        <Button type="submit" disabled={!ready || action.pending || !name.trim()}>{editing ? t('organization.adminSaveRole') : t('organization.adminCreateRole')}</Button>
        {editing && <Button type="button" variant="outline" disabled={action.pending} onClick={clear}>{t('common.cancel')}</Button>}
      </div>
      <ActionFeedback notice={action.notice} />
    </form>
  </section>
}
