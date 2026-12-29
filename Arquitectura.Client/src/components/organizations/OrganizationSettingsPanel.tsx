import { InlineFeedback } from '@/shared/ui/operationalFeedback'
import { useEffect, useRef, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { scopeGridFilters } from '@/components/data-grid/adapters/query/gridQueryKeys'
import { Button } from '@/components/ui/button'
import { TextField, SelectField } from '@/components/ui/fields'
import { PendingButton } from '@/components/ui/pending-button'
import { t, useUiLocale } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import type { OrganizationFailure } from '@/services/organizationsApi'
import { organizationSettingsApi, type Settings } from '@/services/organizationSettingsApi'
import { canImportRequests } from '@/services/requestImportsApi'
import { ImportRequestsPanel } from '@/components/requests/ImportRequestsPanel'
import { organizationQueryFilters, useOrganizationQuery, useOrganizationScope } from './organizationScope'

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
  return <form className="min-w-0 space-y-4 border-t pt-4" onSubmit={event => {event.preventDefault(); void save()}}>
    <div className="grid min-w-0 gap-4 sm:grid-cols-2 sm:items-end">
      <SelectField fieldClassName="min-w-0" className="max-sm:min-h-11" label={t('settings.importEnabled')} value={enabled} onChange={event => setEnabled(event.target.value)} disabled={busy}>
        <option value="">{t('settings.inherit')}</option><option value="true">{t('settings.yes')}</option><option value="false">{t('settings.no')}</option>
      </SelectField>
      <TextField fieldClassName="min-w-0" className="tabular-nums max-sm:min-h-11" label={t('settings.defaultPageSize')} type="number" min={10} max={100} value={pageSize}
        onChange={event => setPageSize(event.target.value)} placeholder={t('settings.inherit')} disabled={busy}/>
    </div>
    <p className="rounded-md bg-info-muted p-3 text-sm text-info tabular-nums">{t('settings.effective', { enabled: t(row.effectiveImportEnabled ? 'settings.yes' : 'settings.no'), size: row.effectiveDefaultPageSize })}</p>
    <PendingButton type="submit" pending={busy} disabled={!valid} className="h-auto whitespace-normal max-sm:min-h-11 max-sm:w-full">{t('settings.save')}</PendingButton>
    {error && <InlineFeedback tone="destructive" role="alert" className="py-3">{error === 'transport' ? t('settings.saveFailed') : problemMessage({ status: error.status, code: error.code }, t('settings.saveFailed'))}</InlineFeedback>}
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
    void client.invalidateQueries(organizationQueryFilters(scope, ['organization-settings']))
    void client.invalidateQueries(scopeGridFilters(scope, ['grids', 'LabRequests', 'definition']))
    void client.invalidateQueries(organizationQueryFilters(scope, ['settings-branches']))
  }
  return <section className="min-w-0 space-y-4 rounded-lg border bg-card p-4" aria-label={t('settings.title')}>
    <h3 className="text-base font-semibold">{t('settings.title')}</h3>
    <p className="text-sm text-muted-foreground">{t('settings.description')}</p>
    <div className="grid min-w-0 gap-3 sm:grid-cols-[minmax(0,1fr)_auto] sm:items-end">
      <SelectField fieldClassName="min-w-0" className="max-sm:min-h-11" label={t('settings.scope')} value={branchId ?? ''} onChange={event => setBranchId(event.target.value || null)}>
        <option value="">{t('settings.company')}</option>
        {branches.data?.ok && branches.data.value.map(branch => <option key={branch.id} value={branch.id}>{branch.name}</option>)}
      </SelectField>
      <Button type="button" variant="outline" onClick={refresh} className="h-auto whitespace-normal max-sm:min-h-11">{t('settings.refresh')}</Button>
    </div>
    {settings.isPending && <p role="status" className="text-sm text-muted-foreground">{t('settings.loading')}</p>}
    {(settings.isError || settings.data?.ok === false) && <InlineFeedback tone="destructive" role="alert" className="py-3">{t('settings.loadFailed')}</InlineFeedback>}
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
  if (settings.isPending) return <p role="status" className="text-sm text-muted-foreground">{t('settings.loading')}</p>
  if (!settings.data?.ok || settings.isError) return <InlineFeedback tone="destructive" role="alert" className="py-3">{t('settings.loadFailed')}</InlineFeedback>
  if (!settings.data.value.effectiveImportEnabled) return <InlineFeedback tone="warning" role="status" className="py-3">{t('settings.importDisabled')}</InlineFeedback>
  return <ImportRequestsPanel/>
}

export function ConfiguredImportRequestsPanel() {
  const scope = useOrganizationScope()
  return canImportRequests(scope.permissions) ? <ConfiguredImport/> : null
}
