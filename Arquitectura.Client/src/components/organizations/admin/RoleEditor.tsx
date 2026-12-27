import { useId, useState, type FormEvent } from 'react'
import { PendingButton } from '@/components/ui/pending-button'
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
  return <fieldset disabled={disabled} className="grid min-w-0 gap-1 lg:grid-cols-2">
    <legend className="mb-1 text-sm font-medium">{t('organization.adminRolePermissions')}</legend>
    {values.length === 0 && <p className="text-sm text-muted-foreground">{t('organization.noPermissions')}</p>}
    {values.map((code, index) => {
      const description = organizationPermissionLabel(code)
      const descriptionId = `${prefix}-${index}`
      return <label key={code} className="flex min-h-9 min-w-0 items-start gap-2 rounded-md p-2 text-sm hover:bg-muted max-sm:min-h-11">
        <input type="checkbox" className="mt-1 size-4 shrink-0 accent-primary focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2" checked={selected.includes(code)} aria-label={code} aria-describedby={description ? descriptionId : undefined}
          onChange={event => onChange(event.target.checked ? [...selected, code] : selected.filter(item => item !== code))} />
        <span className="min-w-0 space-y-0.5 break-words">
          {description && <span id={descriptionId}>{description}</span>}
          <code className="block break-all font-mono text-xs text-muted-foreground">{code}</code>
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
  return <section className="min-w-0 space-y-4 rounded-lg border bg-card p-4" aria-label={t('organization.adminRoles')}>
    <h3 className="text-base font-semibold">{t('organization.adminRoles')}</h3>
    {roles.length === 0 && <p className="rounded-md bg-muted p-3 text-sm text-muted-foreground">{t('organization.adminNoRoles')}</p>}
    <ul className="divide-y border-t">
      {roles.map(role => {
        const allowed = role.permissions.every(code => scope.permissions.includes(code))
        return <li key={role.roleId} className="flex min-w-0 flex-col gap-3 py-3 sm:flex-row sm:items-start sm:justify-between">
          <div className="min-w-0"><p className="break-words font-medium">{role.name}</p>
            <p className="break-words text-[0.8125rem] text-muted-foreground">{role.permissions.map(code => { const label = organizationPermissionLabel(code); return label ? `${label} (${code})` : code }).join(' · ') || t('organization.noPermissions')}</p></div>
          <Button type="button" size="sm" variant="outline" className="shrink-0 max-sm:min-h-11" disabled={!allowed || !ready || action.pending}
            aria-label={t('organization.adminEditRole', { name: role.name })}
            onClick={() => { action.clearNotice(); setEditing(role.roleId); setName(role.name); setPermissions(role.permissions) }}>
            {t('common.edit')}
          </Button>
        </li>
      })}
    </ul>
    <form onSubmit={save} className="min-w-0 space-y-3 border-t pt-4">
      <h4 className="font-medium text-sm">{editing ? t('organization.adminEditRoleTitle') : t('organization.adminNewRole')}</h4>
      <TextField label={t('organization.adminRoleName')} maxLength={100} className="max-sm:min-h-11"
        value={name} disabled={action.pending} onChange={event => setName(event.target.value)} />
      <PermissionChoices values={scope.permissions} selected={permissions} disabled={action.pending} onChange={setPermissions} />
      <div className="flex flex-col gap-2 sm:flex-row sm:flex-wrap">
        <PendingButton type="submit" pending={action.pending} disabled={!ready || !name.trim()} className="h-auto whitespace-normal max-sm:min-h-11">{editing ? t('organization.adminSaveRole') : t('organization.adminCreateRole')}</PendingButton>
        {editing && <Button type="button" variant="outline" disabled={action.pending} className="max-sm:min-h-11" onClick={clear}>{t('common.cancel')}</Button>}
      </div>
      <ActionFeedback notice={action.notice} />
    </form>
  </section>
}
