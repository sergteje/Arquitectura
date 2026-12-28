import { useState } from 'react'
import { Calendar } from '@/components/ui/calendar'
import { DatePicker, DateRangePicker } from '@/components/ui/date-picker'
import { Label } from '@/components/ui/label'
import { type DateRange } from '@/shared/utils/dateOnly'
import { t } from '@/lib/uiText'

const fiscal = { min: '2027-01-01', max: '2027-12-31', closed: [{ start: '2027-02-08', end: '2027-02-12' }] }

export function DateExamples() {
  const [day, setDay] = useState('2027-02-04')
  const [date, setDate] = useState('2027-02-10')
  const [range, setRange] = useState<DateRange>({ start: '2027-02-15', end: '2027-02-19' })
  return <div className="space-y-5">
    <div className="space-y-2 rounded-md border p-3">
      <h3 className="text-sm font-semibold">{t('dates.calendar')}</h3>
      <p className="text-sm text-muted-foreground">{t('dates.fiscalHint')}</p>
      <Calendar mode="single" value={day} onValueChange={setDay} limits={fiscal}/>
      <output className="block text-center text-xs tabular-nums text-muted-foreground">{day || t('dates.empty')}</output>
    </div>
    <div className="space-y-2">
      <Label htmlFor="suite-date">{t('dates.singleExample')}</Label>
      <DatePicker id="suite-date" value={date} onValueChange={setDate} limits={fiscal}/>
      <output className="text-xs tabular-nums text-muted-foreground">{date || t('dates.empty')}</output>
    </div>
    <div className="space-y-2">
      <h3 className="text-sm font-semibold">{t('dates.rangeExample')}</h3>
      <DateRangePicker value={range} onValueChange={setRange} limits={fiscal} presets={[
        { label: t('dates.fiscalMonth'), value: { start: '2027-03-01', end: '2027-03-31' } },
        { label: t('dates.fiscalQuarter'), value: { start: '2027-04-01', end: '2027-06-30' } },
        { label: t('dates.fiscalYear'), value: { start: fiscal.min, end: fiscal.max } },
        { label: t('dates.closedPeriod'), value: { start: '2027-02-01', end: '2027-02-28' } },
      ]}/>
      <output className="text-xs tabular-nums text-muted-foreground">{range.start || '—'} / {range.end || '—'}</output>
    </div>
    <div className="grid gap-3 sm:grid-cols-2">
      <div className="space-y-2"><Label htmlFor="suite-date-readonly">{t('dates.readonly')}</Label><DatePicker id="suite-date-readonly" readOnly value="2027-03-01" onValueChange={() => {}}/></div>
      <div className="space-y-2"><Label htmlFor="suite-date-disabled">{t('dates.disabled')}</Label><DatePicker id="suite-date-disabled" disabled value="2027-03-01" onValueChange={() => {}}/></div>
    </div>
    <div className="space-y-2"><Label htmlFor="suite-date-loading">{t('dates.loading')}</Label><DatePicker id="suite-date-loading" loading value="" onValueChange={() => {}}/></div>
  </div>
}
