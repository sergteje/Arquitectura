import { useEffect, useRef, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { scopeGridFilters } from '@/components/data-grid/adapters/query/gridQueryKeys'
import { Button } from '@/components/ui/button'
import { t, useUiLocale } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import type { OrganizationFailure } from '@/services/organizationsApi'
import { organizationSettingsApi, type Settings } from '@/services/organizationSettingsApi'
import { canImportRequests } from '@/services/requestImportsApi'
import { ImportRequestsPanel } from '@/components/requests/ImportRequestsPanel'
import { organizationQueryKey, useOrganizationQuery, useOrganizationScope } from './organizationScope'

const settingsKey = (branchId: string | null) => ['organization-settings', branchId] as const

function SettingsForm({ row, onSaved }: { row: Settings; onSaved: () => void }) {
  const scope = useOrganizationScope()
  const operation = useRef<AbortController | null>(null)
  const [enabled, setEnabled] = useState(row.importEnabled === null ? '' : String(row.importEnabled))
  const [pageSize, setPageSize] = useState(row.defaultPageSize === null ? '' : String(row.defaultPageSize))
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<OrganizationFailure['error'] | 'transport' | null>(null)
  useEffect(() => () => { operation.current?.abort(); operation.current = null }, [])
  const valid = pageSize === '' || (/^\d{2,3}$/.test(pageSize) && Number(pageSize) >= 10 && Number(pageSize) <= 100)
  async function save() {
    if (!valid || operation.current || !scope.isCurrent()) return
    const controller = new AbortController()
    operation.current = controller
    setBusy(true); setError(null)
    try {
      const result = await organizationSettingsApi.fetch(scope, row.branchId, controller.signal,
        { version: row.version, importEnabled: enabled === '' ? null : enabled === 'true',
          defaultPageSize: pageSize === '' ? null : Number(pageSize) })
      if (controller.signal.aborted || !scope.isCurrent()) return
      if (result.ok) onSaved()
      else setError(result.error)
    } catch { if (!controller.signal.aborted && scope.isCurrent()) setError('transport') }
    finally { if (operation.current === controller) { operation.current = null; setBusy(false) } }
  }
  return <form className="space-y-3" onSubmit={event => {event.preventDefault(); void save()}}>
    <label className="flex flex-col gap-1">{t('settings.importEnabled')}
      <select className="rounded border bg-background p-2" value={enabled} onChange={event => setEnabled(event.target.value)} disabled={busy}>
        <option value="">{t('settings.inherit')}</option><option value="true">{t('settings.yes')}</option><option value="false">{t('settings.no')}</option>
      </select>
    </label>
    <label className="flex flex-col gap-1">{t('settings.defaultPageSize')}
      <input type="number" min={10} max={100} value={pageSize} onChange={event => setPageSize(event.target.value)}
        placeholder={t('settings.inherit')} className="rounded border bg-background p-2" disabled={busy}/>
    </label>
    <p>{t('settings.effective', { enabled: t(row.effectiveImportEnabled ? 'settings.yes' : 'settings.no'), size: row.effectiveDefaultPageSize })}</p>
    <Button type="submit" disabled={!valid || busy}>{t('settings.save')}</Button>
    {error && <p role="alert">{error === 'transport' ? t('settings.saveFailed') : problemMessage({ status: error.status, code: error.code }, t('settings.saveFailed'))}</p>}
  </form>
}

function SettingsManagement() {
  useUiLocale()
  const scope = useOrganizationScope()
  const client = useQueryClient()
  const [branchId, setBranchId] = useState<string | null>(null)
  const branches = useOrganizationQuery(['settings-branches'], (current, signal) => organizationSettingsApi.branches(current, signal))
  const settings = useOrganizationQuery(settingsKey(branchId), (current, signal) => organizationSettingsApi.fetch(current, branchId, signal))
  const current = settings.data?.ok ? settings.data.value : null
  function refresh() {
    const prefix = organizationQueryKey(scope, []).slice(0, -1)
    void client.invalidateQueries({ queryKey: prefix,
      predicate: query => query.queryKey[prefix.length + 1] === 'organization-settings' })
    void client.invalidateQueries(scopeGridFilters(scope, ['grids', 'LabRequests', 'definition']))
    void branches.refetch()
  }
  return <section className="space-y-3 rounded border p-4" aria-label={t('settings.title')}>
    <h3 className="font-semibold">{t('settings.title')}</h3>
    <p>{t('settings.description')}</p>
    <label className="flex flex-col gap-1">{t('settings.scope')}
      <select className="rounded border bg-background p-2" value={branchId ?? ''} onChange={event => setBranchId(event.target.value || null)}>
        <option value="">{t('settings.company')}</option>
        {branches.data?.ok && branches.data.value.map(branch => <option key={branch.id} value={branch.id}>{branch.name}</option>)}
      </select>
    </label>
    <Button type="button" variant="outline" onClick={refresh}>{t('settings.refresh')}</Button>
    {settings.isPending && <p role="status">{t('settings.loading')}</p>}
    {(settings.isError || settings.data?.ok === false) && <p role="alert">{t('settings.loadFailed')}</p>}
    {current && <SettingsForm key={(current.branchId ?? 'company') + current.version} row={current} onSaved={refresh} />}
  </section>
}

export function OrganizationSettingsPanel() {
  const scope = useOrganizationScope()
  return scope.permissions.includes('organizations.roles.manage') ? <SettingsManagement/> : null
}

function ConfiguredImport() {
  useUiLocale()
  const settings = useOrganizationQuery(settingsKey(null), (scope, signal) => organizationSettingsApi.fetch(scope, null, signal))
  if (settings.isPending) return <p role="status">{t('settings.loading')}</p>
  if (!settings.data?.ok || settings.isError) return <p role="alert">{t('settings.loadFailed')}</p>
  if (!settings.data.value.effectiveImportEnabled) return <p role="status">{t('settings.importDisabled')}</p>
  return <ImportRequestsPanel/>
}

export function ConfiguredImportRequestsPanel() {
  const scope = useOrganizationScope()
  return canImportRequests(scope.permissions) ? <ConfiguredImport/> : null
}
