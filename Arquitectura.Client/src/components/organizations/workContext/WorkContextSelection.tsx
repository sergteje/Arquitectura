import { InlineFeedback } from '@/shared/ui/operationalFeedback'
import { SelectField, TextField } from '@/components/ui/fields'
import { t, useUiLocale } from '@/lib/uiText'
import { changeSelection, selectionOptions, type Selection, type WorkContext } from './workContextModel'

/** Option semantics stay with the feature; SelectField is the shared control. */
export function WorkContextSelection({ data, selected, onChange }: {
  data: WorkContext; selected: Selection; onChange: (selection: Selection) => void
}) {
  useUiLocale()
  const { branches, centers, periods, valid } = selectionOptions(data, selected)
  const change = (key: keyof Selection, value: string) => onChange(changeSelection(selected, key, value))
  return <div className="min-w-0 space-y-4 rounded-lg border bg-card p-4">
    <p className="text-sm text-muted-foreground">{t('work.scopeDescription')}</p>
    <div className="grid min-w-0 gap-4 sm:grid-cols-2 lg:grid-cols-3">
      <SelectField fieldClassName="min-w-0" className="max-sm:min-h-11" label={t('work.branch')} value={selected.branchId} onChange={event => change('branchId', event.target.value)}>
        <option value="">{t('work.select')}</option>
        {branches.map(item => <option key={item.branchId} value={item.branchId}>{item.name}</option>)}
      </SelectField>
      <SelectField fieldClassName="min-w-0" className="max-sm:min-h-11" label={t('work.center')} value={selected.workCenterId} onChange={event => change('workCenterId', event.target.value)}>
        <option value="">{t('work.select')}</option>
        {centers.map(item => <option key={item.workCenterId} value={item.workCenterId}>{item.name}</option>)}
      </SelectField>
      <SelectField fieldClassName="min-w-0" className="max-sm:min-h-11" label={t('work.year')} value={selected.fiscalYearId} onChange={event => change('fiscalYearId', event.target.value)}>
        <option value="">{t('work.select')}</option>
        {data.years.map(item => <option key={item.fiscalYearId} value={item.fiscalYearId}>{item.name}</option>)}
      </SelectField>
      <SelectField fieldClassName="min-w-0" className="max-sm:min-h-11" label={t('work.period')} value={selected.periodId} onChange={event => change('periodId', event.target.value)}>
        <option value="">{t('work.select')}</option>
        {periods.map(item => <option key={item.periodId} value={item.periodId}>{item.name}{item.isClosed && ' · ' + t('work.closed')}</option>)}
      </SelectField>
      <TextField fieldClassName="min-w-0" className="min-w-0 max-sm:min-h-11" label={t('work.date')} type="date" value={selected.documentDate} onChange={event => change('documentDate', event.target.value)} />
    </div>
    <InlineFeedback tone={valid ? 'success' : 'info'} role="status" className="py-3">
      {t(valid ? 'work.valid' : 'work.incomplete')}
    </InlineFeedback>
  </div>
}
