import { useEffect, useRef, useState } from 'react'
import { Button } from '@/components/ui/button'
import { TextField, SelectField } from '@/components/ui/fields'
import { PendingButton } from '@/components/ui/pending-button'
import { documentSeriesApi, validSeriesPrefix, type DocumentSeries } from '@/services/documentSeriesApi'
import { problemMessage } from '@/lib/problem'
import type { OrganizationFailure } from '@/services/organizationsApi'
import { t, useUiLocale } from '@/lib/uiText'
import { useOrganizationQuery, useOrganizationScope } from './organizationScope'

function SeriesEditor({ value, onSaved }: { value: DocumentSeries; onSaved: () => void }) {
  const scope = useOrganizationScope()
  const operation = useRef<AbortController | null>(null)
  const [prefix, setPrefix] = useState(value.prefix ?? '')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<OrganizationFailure['error'] | 'transport' | null>(null)
  useEffect(() => () => { operation.current?.abort(); operation.current = null }, [])
  async function save() {
    if (!scope.isCurrent() || operation.current || !validSeriesPrefix(prefix) || value.lastIssued > 0) return
    const controller = new AbortController(); operation.current = controller
    setBusy(true); setError(null)
    try {
      const result = await documentSeriesApi.series(scope, value.fiscalYearId, controller.signal, { prefix, version: value.version })
      if (controller.signal.aborted || !scope.isCurrent()) return
      if (result.ok) onSaved()
      else setError(result.error)
    } catch { if (!controller.signal.aborted && scope.isCurrent()) setError('transport') }
    finally { if (operation.current === controller) { operation.current = null; setBusy(false) } }
  }
  return <form className="min-w-0 space-y-4 border-t pt-4" onSubmit={event => {event.preventDefault(); void save()}}>
    <TextField fieldClassName="min-w-0" className="font-mono max-sm:min-h-11" label={t('series.prefix')} value={prefix} maxLength={12}
      disabled={busy || value.lastIssued > 0} onChange={event => setPrefix(event.target.value)} />
    <p className="rounded-md bg-muted p-3 text-sm text-muted-foreground tabular-nums">{t('series.lastIssued',{ number: value.lastIssued })}</p>
    {value.lastIssued > 0 && <p className="rounded-md bg-warning-muted p-3 text-sm text-warning">{t('series.locked')}</p>}
    <PendingButton type="submit" pending={busy} disabled={!validSeriesPrefix(prefix) || value.lastIssued > 0} className="h-auto whitespace-normal max-sm:min-h-11 max-sm:w-full">{t('series.save')}</PendingButton>
    {error && <p role="alert" className="break-words rounded-md bg-destructive-muted p-3 text-sm text-destructive">{error === 'transport' ? t('series.saveFailed') : problemMessage({ status: error.status, code: error.code }, t('series.saveFailed'))}</p>}
  </form>
}

function SeriesForYear({ year }: { year: string }) {
  const query = useOrganizationQuery(['document-series',year], (scope, signal) => documentSeriesApi.series(scope, year, signal))
  return <>
    <Button type="button" variant="outline" className="h-auto whitespace-normal max-sm:min-h-11 max-sm:w-full" onClick={() => void query.refetch()}>{t('series.refresh')}</Button>
    {query.isPending && <p role="status" className="text-sm text-muted-foreground">{t('series.loading')}</p>}
    {(query.isError || query.data?.ok === false) && <p role="alert" className="break-words rounded-md bg-destructive-muted p-3 text-sm text-destructive">{t('series.loadFailed')}</p>}
    {query.data?.ok && <SeriesEditor key={query.data.value.version} value={query.data.value} onSaved={() => void query.refetch()} />}
  </>
}

function SeriesManagement() {
  useUiLocale()
  const [year, setYear] = useState('')
  const years = useOrganizationQuery(['document-series-years'], (scope, signal) => documentSeriesApi.years(scope, signal))
  return <section className="min-w-0 space-y-4 rounded-lg border bg-card p-4" aria-label={t('series.title')}>
    <h3 className="text-base font-semibold">{t('series.title')}</h3>
    <p className="text-sm text-muted-foreground">{t('series.description')}</p>
    <div className="grid min-w-0 gap-3 sm:grid-cols-[minmax(0,1fr)_auto] sm:items-end">
      <SelectField fieldClassName="min-w-0" className="max-sm:min-h-11" label={t('series.year')} value={year} onChange={event => setYear(event.target.value)}>
        <option value="">{t('series.selectYear')}</option>
        {years.data?.ok && years.data.value.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
      </SelectField>
      <Button type="button" variant="outline" onClick={() => void years.refetch()} className="h-auto whitespace-normal max-sm:min-h-11">{t('series.refreshYears')}</Button>
    </div>
    {years.isPending && <p role="status" className="text-sm text-muted-foreground">{t('series.loading')}</p>}
    {(years.isError || years.data?.ok === false) && <p role="alert" className="break-words rounded-md bg-destructive-muted p-3 text-sm text-destructive">{t('series.loadFailed')}</p>}
    {year && <SeriesForYear key={year} year={year}/>}
  </section>
}

export function DocumentSeriesPanel() {
  const scope = useOrganizationScope()
  return scope.permissions.includes('organizations.roles.manage') ? <SeriesManagement/> : null
}
