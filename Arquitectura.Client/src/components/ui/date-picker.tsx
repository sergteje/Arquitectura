import { forwardRef, lazy, Suspense, useId, useState, type ComponentProps } from 'react'
import { CalendarDays } from 'lucide-react'
import { Button } from './button'
import { Dialog, DialogClose, DialogContent, DialogDescription, DialogHeader, DialogTitle, DialogTrigger } from './dialog'
import { TextField } from './fields'
import { Input } from './input'
import { isDateAllowed, isRangeAllowed, monthDateRange, todayDateOnly, type DateLimits, type DateRange } from '@/shared/utils/dateOnly'
import { cn } from '@/lib/utils'
import { t, useUiLocale } from '@/lib/uiText'

const Calendar = lazy(() => import('./calendar').then(module => ({ default: module.Calendar })))

function CalendarLoading() {
  useUiLocale()
  return <p role="status" className="min-h-32 text-center text-sm text-muted-foreground">{t('dates.calendarLoading')}</p>
}

type DatePickerProps = Omit<ComponentProps<typeof Input>, 'type' | 'defaultValue' | 'value' | 'onChange' | 'min' | 'max'> & {
  value: string
  onValueChange: (value: string) => void
  limits?: DateLimits
  calendarLabel?: string
  loading?: boolean
}

/** Native editable date field, with a styled accessible calendar as an optional control. */
export const DatePicker = forwardRef<HTMLInputElement, DatePickerProps>(function DatePicker({
  value, onValueChange, limits, disabled, readOnly, calendarLabel, loading, className,
  'aria-invalid': invalid, 'aria-describedby': describedBy, ...input
}, ref) {
  useUiLocale()
  const [open, setOpen] = useState(false)
  const errorId = useId()
  const unavailable = Boolean(value && !isDateAllowed(value, limits))
  const blocked = disabled || loading
  const today = todayDateOnly()
  const select = (day: string) => { onValueChange(day); setOpen(false) }
  return <div className="min-w-0 space-y-1" aria-busy={loading}>
    <div className="flex min-w-0 items-center gap-2">
      <Input {...input} ref={ref} type="date" className={cn('min-w-0 max-sm:min-h-11', className)} value={value}
        min={limits?.min} max={limits?.max} disabled={blocked} readOnly={readOnly}
        aria-invalid={invalid === true || invalid === 'true' || invalid === 'grammar' || invalid === 'spelling' || unavailable} aria-describedby={[describedBy, unavailable ? errorId : undefined].filter(Boolean).join(' ') || undefined}
        onChange={event => onValueChange(event.target.value)} />
      <Dialog open={open} onOpenChange={setOpen}>
        <DialogTrigger asChild><Button type="button" size="icon" variant="outline" disabled={blocked || readOnly} aria-label={calendarLabel ?? t('dates.open')} className="shrink-0 max-sm:size-11"><CalendarDays aria-hidden="true" className="size-4"/></Button></DialogTrigger>
        <DialogContent className="max-w-[25rem]">
          <DialogHeader><DialogTitle>{calendarLabel ?? t('dates.open')}</DialogTitle><DialogDescription>{t('dates.calendarHint')}</DialogDescription></DialogHeader>
          <Suspense fallback={<CalendarLoading/>}><Calendar mode="single" value={value} onValueChange={select} limits={limits} disabled={blocked} readOnly={readOnly} autoFocus /></Suspense>
          <div className="flex flex-wrap justify-end gap-2">
            <Button type="button" variant="outline" disabled={blocked || readOnly || !isDateAllowed(today, limits)} onClick={() => select(today)}>{t('dates.today')}</Button>
            <Button type="button" variant="outline" disabled={blocked || readOnly} onClick={() => select('')}>{t('dates.clear')}</Button>
          </div>
        </DialogContent>
      </Dialog>
    </div>
    {loading && <p role="status" className="text-sm text-muted-foreground">{t('dates.loading')}</p>}
    {unavailable && <p id={errorId} role="alert" className="text-sm text-destructive">{t('dates.unavailable')}</p>}
  </div>
})

type RangePreset = { label: string; value: DateRange }
type DateRangePickerProps = {
  value: DateRange
  onValueChange: (value: DateRange) => void
  limits?: DateLimits
  presets?: readonly RangePreset[]
  disabled?: boolean
  readOnly?: boolean
  calendarLabel?: string
  loading?: boolean
  startName?: string
  endName?: string
  required?: boolean
}

/** Fiscal constraints and presets come from the caller, not from company assumptions. */
export function DateRangePicker({ value, onValueChange, limits, presets = [], disabled, readOnly, calendarLabel, loading, startName, endName, required }: DateRangePickerProps) {
  useUiLocale()
  const [open, setOpen] = useState(false)
  const invalid = Boolean((value.start || value.end) && !isRangeAllowed(value, limits))
  const errorId = useId()
  const blocked = disabled || loading
  const today = todayDateOnly()
  const month = monthDateRange(today)
  const availablePresets = [{ label: t('dates.today'), value: { start: today, end: today } }, ...(month ? [{ label: t('dates.currentMonth'), value: month }] : []), ...presets]
  const selectPreset = (range: DateRange) => { onValueChange(range); setOpen(false) }
  return <div className="min-w-0 space-y-2" aria-busy={loading}>
    <div className="grid min-w-0 gap-2 sm:grid-cols-2">
      <TextField label={t('dates.start')} name={startName} required={required} type="date" value={value.start} disabled={blocked} readOnly={readOnly} min={limits?.min} max={limits?.max}
        aria-invalid={invalid} aria-describedby={invalid ? errorId : undefined} onChange={event => onValueChange({ ...value, start: event.target.value })} />
      <TextField label={t('dates.end')} name={endName} required={required} type="date" value={value.end} disabled={blocked} readOnly={readOnly} min={limits?.min} max={limits?.max}
        aria-invalid={invalid} aria-describedby={invalid ? errorId : undefined} onChange={event => onValueChange({ ...value, end: event.target.value })} />
    </div>
    {loading && <p role="status" className="text-sm text-muted-foreground">{t('dates.loading')}</p>}
    {invalid && <p id={errorId} role="alert" className="text-sm text-destructive">{t('dates.invalidRange')}</p>}
    <Dialog open={open} onOpenChange={setOpen}>
      <DialogTrigger asChild><Button type="button" variant="outline" disabled={blocked || readOnly}><CalendarDays className="size-4" aria-hidden="true"/>{calendarLabel ?? t('dates.openRange')}</Button></DialogTrigger>
      <DialogContent className="max-w-[25rem]">
        <DialogHeader><DialogTitle>{calendarLabel ?? t('dates.openRange')}</DialogTitle><DialogDescription>{t('dates.rangeHint')}</DialogDescription></DialogHeader>
        <Suspense fallback={<CalendarLoading/>}><Calendar mode="range" value={value} onValueChange={onValueChange} limits={limits} disabled={blocked} readOnly={readOnly} autoFocus /></Suspense>
        <div className="flex flex-wrap gap-2" role="group" aria-label={t('dates.presets')}>
          {availablePresets.map(preset => <Button key={`${preset.label}:${preset.value.start}:${preset.value.end}`} type="button" variant="outline" disabled={blocked || readOnly || !isRangeAllowed(preset.value, limits)} onClick={() => selectPreset(preset.value)}>{preset.label}</Button>)}
        </div>
        <div className="flex flex-wrap justify-end gap-2">
          <Button type="button" variant="outline" disabled={blocked || readOnly} onClick={() => selectPreset({ start: '', end: '' })}>{t('dates.clear')}</Button>
          <DialogClose asChild><Button type="button">{t('common.close')}</Button></DialogClose>
        </div>
      </DialogContent>
    </Dialog>
  </div>
}
