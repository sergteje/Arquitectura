import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { SelectField, TextField } from '@/components/ui/fields'
import { t, useUiLocale } from '@/lib/uiText'
import { isDocumentDate, type WorkContext, type WorkContextMutation } from './workContextModel'

export function WorkContextAdministration({ data, pending, mutate }: {
  data: WorkContext | null; pending: boolean; mutate: (action: WorkContextMutation) => Promise<void>
}) {
  useUiLocale()
  const [name, setName] = useState('')
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [user, setUser] = useState('')
  const [branchId, setBranchId] = useState('')
  const [yearId, setYearId] = useState('')
  const [periodId, setPeriodId] = useState('')
  if (!data) return null
  const validName = Boolean(name.trim())
  const validDates = isDocumentDate(from) && isDocumentDate(to) && from <= to
  const branch = data.branches.find(item => item.branchId === branchId)
  const year = data.years.find(item => item.fiscalYearId === yearId)
  const periods = data.periods.filter(item => item.fiscalYearId === yearId)
  const period = periods.find(item => item.periodId === periodId)
  const userId = /^\d+$/.test(user) && Number(user) >= 1 && Number(user) <= 2147483647 ? Number(user) : null

  return <details className="min-w-0 rounded-lg border bg-card p-4">
    <summary className="min-h-9 cursor-pointer rounded-sm py-2 text-base max-sm:min-h-11 font-semibold focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2">{t('work.manage')}</summary>
    <div className="mt-4 min-w-0 space-y-4">
      <div className="grid min-w-0 gap-3 sm:grid-cols-2 sm:items-end">
        <TextField label={t('work.name')} maxLength={100} value={name} fieldClassName="min-w-0" className="max-sm:min-h-11"
          onChange={event => setName(event.target.value)} />
        <Button type="button" className="h-auto whitespace-normal max-sm:min-h-11"
          disabled={!validName || pending} onClick={() => void mutate({ action: 'branch', name })}>{t('work.newBranch')}</Button>
        <SelectField fieldClassName="min-w-0" className="max-sm:min-h-11" label={t('work.adminBranch')} value={branchId} onChange={event => setBranchId(event.target.value)}>
          <option value="">{t('work.select')}</option>
          {data.branches.map(item => <option key={item.branchId} value={item.branchId}>{item.name}</option>)}
        </SelectField>
        <Button type="button" className="h-auto whitespace-normal max-sm:min-h-11"
          disabled={!validName || !branch || pending} onClick={() => void mutate({ action: 'center', name, branchId })}>{t('work.newCenter')}</Button>
      </div>
      <div className="grid min-w-0 gap-3 border-t pt-4 sm:grid-cols-2 sm:items-end">
        <TextField fieldClassName="min-w-0" className="min-w-0 max-sm:min-h-11" label={t('work.from')} type="date" value={from} onChange={event => setFrom(event.target.value)} />
        <TextField fieldClassName="min-w-0" className="min-w-0 max-sm:min-h-11" label={t('work.to')} type="date" value={to} onChange={event => setTo(event.target.value)} />
        <Button type="button" className="h-auto whitespace-normal max-sm:min-h-11 sm:col-span-2 sm:justify-self-start"
          disabled={!validName || !validDates || pending} onClick={() => void mutate({ action: 'year', name, startsOn: from, endsOn: to })}>{t('work.newYear')}</Button>
        <SelectField fieldClassName="min-w-0" className="max-sm:min-h-11" label={t('work.adminYear')} value={yearId} onChange={event => { setYearId(event.target.value); setPeriodId('') }}>
          <option value="">{t('work.select')}</option>
          {data.years.map(item => <option key={item.fiscalYearId} value={item.fiscalYearId}>{item.name}</option>)}
        </SelectField>
        <Button type="button" className="h-auto whitespace-normal max-sm:min-h-11"
          disabled={!validName || !validDates || !year || pending} onClick={() => void mutate({ action: 'period', name, fiscalYearId: yearId, startsOn: from, endsOn: to })}>{t('work.newPeriod')}</Button>
        <SelectField fieldClassName="min-w-0 sm:col-span-2" className="max-sm:min-h-11" label={t('work.adminPeriod')} value={periodId} onChange={event => setPeriodId(event.target.value)}>
          <option value="">{t('work.select')}</option>
          {periods.map(item => <option key={item.periodId} value={item.periodId}>{item.name}{item.isClosed && ' · ' + t('work.closed')}</option>)}
        </SelectField>
        <Button type="button" variant="destructive" className="h-auto whitespace-normal max-sm:min-h-11"
          disabled={!period || pending || period.isClosed} onClick={() => void mutate({ action: 'close', fiscalYearId: yearId, periodId })}>{t('work.close')}</Button>
        <Button type="button" variant="outline" className="h-auto whitespace-normal max-sm:min-h-11"
          disabled={!period || pending || !period.isClosed} onClick={() => void mutate({ action: 'reopen', fiscalYearId: yearId, periodId })}>{t('work.reopen')}</Button>
      </div>
      <div className="grid min-w-0 gap-3 border-t pt-4 sm:grid-cols-2 sm:items-end">
        <TextField fieldClassName="min-w-0 sm:col-span-2" className="max-sm:min-h-11" label={t('work.user')} inputMode="numeric" value={user} onChange={event => setUser(event.target.value)} />
        {(['grant', 'revoke'] as const).map(action => (
          <Button type="button" key={action} variant={action === 'grant' ? 'default' : 'destructive'}
            className="h-auto whitespace-normal max-sm:min-h-11" disabled={!branch || userId === null || pending}
            onClick={() => { if (userId !== null) void mutate({ action, branchId, targetUserId: userId }) }}>
            {t(action === 'grant' ? 'work.grant' : 'work.revoke')}
          </Button>
        ))}
      </div>
    </div>
  </details>
}
