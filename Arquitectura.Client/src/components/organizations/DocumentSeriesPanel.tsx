import { useEffect, useRef, useState } from 'react'
import { Button } from '@/components/ui/button'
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
  return <form className="space-y-2" onSubmit={event => {event.preventDefault(); void save()}}>
    <label className="flex flex-col gap-1">{t('series.prefix')}
      <input className="rounded border bg-background p-2" value={prefix} maxLength={12}
        disabled={busy || value.lastIssued > 0} onChange={event => setPrefix(event.target.value)} />
    </label>
    <p>{t('series.lastIssued',{ number: value.lastIssued })}</p>
    {value.lastIssued > 0 && <p>{t('series.locked')}</p>}
    <Button type="submit" disabled={!validSeriesPrefix(prefix) || busy || value.lastIssued > 0}>{t('series.save')}</Button>
    {error && <p role="alert">{error === 'transport' ? t('series.saveFailed') : problemMessage({ status: error.status, code: error.code }, t('series.saveFailed'))}</p>}
  </form>
}

function SeriesForYear({ year }: { year: string }) {
  const query = useOrganizationQuery(['document-series',year], (scope, signal) => documentSeriesApi.series(scope, year, signal))
  return <>
    <Button type="button" variant="outline" onClick={() => void query.refetch()}>{t('series.refresh')}</Button>
    {query.isPending && <p role="status">{t('series.loading')}</p>}
    {(query.isError || query.data?.ok === false) && <p role="alert">{t('series.loadFailed')}</p>}
    {query.data?.ok && <SeriesEditor key={query.data.value.version} value={query.data.value} onSaved={() => void query.refetch()} />}
  </>
}

function SeriesManagement() {
  useUiLocale()
  const [year, setYear] = useState('')
  const years = useOrganizationQuery(['document-series-years'], (scope, signal) => documentSeriesApi.years(scope, signal))
  return <section className="space-y-3 rounded border p-4" aria-label={t('series.title')}>
    <h3 className="font-semibold">{t('series.title')}</h3>
    <p>{t('series.description')}</p>
    <label className="flex flex-col gap-1">{t('series.year')}
      <select className="rounded border bg-background p-2" value={year} onChange={event => setYear(event.target.value)}>
        <option value="">{t('series.selectYear')}</option>
        {years.data?.ok && years.data.value.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
      </select>
    </label>
    <Button type="button" variant="outline" onClick={() => void years.refetch()}>{t('series.refreshYears')}</Button>
    {years.isPending && <p role="status">{t('series.loading')}</p>}
    {(years.isError || years.data?.ok === false) && <p role="alert">{t('series.loadFailed')}</p>}
    {year && <SeriesForYear key={year} year={year}/>}
  </section>
}

export function DocumentSeriesPanel() {
  const scope = useOrganizationScope()
  return scope.permissions.includes('organizations.roles.manage') ? <SeriesManagement/> : null
}
