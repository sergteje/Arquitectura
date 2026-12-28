import { DayPicker, type DayPickerProps } from '@daypicker/react'
import { es } from '@daypicker/react/locale/es'
import { enUS } from '@daypicker/react/locale/en-US'
import '@daypicker/react/style.css'
import './calendar.css'
import { isDateAllowed, isRangeAllowed, parseDateOnly, todayDateOnly, toDateOnly, type DateLimits, type DateRange } from '@/shared/utils/dateOnly'
import { t, useUiLocale } from '@/lib/uiText'

type CommonProps = { limits?: DateLimits; disabled?: boolean; readOnly?: boolean; autoFocus?: boolean; defaultMonth?: string }
type CalendarProps = CommonProps & (
  { mode: 'single'; value: string; onValueChange: (value: string) => void } |
  { mode: 'range'; value: DateRange; onValueChange: (value: DateRange) => void }
)

/** Controlled calendar. The public contract is always date-only ISO, not Date. */
export function Calendar(props: CalendarProps) {
  const locale = useUiLocale()
  const { limits = {}, disabled, readOnly } = props
  const today = parseDateOnly(todayDateOnly())!
  const selected = parseDateOnly(props.mode === 'single' ? props.value : props.value.start)
  const initialMonth = selected ?? parseDateOnly(props.defaultMonth ?? '') ?? parseDateOnly(limits.min ?? '') ?? today
  const startMonth = parseDateOnly(limits.min ?? '') ?? parseDateOnly(`${Math.max(initialMonth.getUTCFullYear() - 100, 1).toString().padStart(4, '0')}-01-01`)
  const endMonth = parseDateOnly(limits.max ?? '') ?? parseDateOnly(`${Math.min(Math.max(initialMonth.getUTCFullYear(), today.getUTCFullYear()) + 10, 9999)}-12-31`)
  const formatDay = new Intl.DateTimeFormat(locale, { dateStyle: 'full', timeZone: 'UTC' })
  const common = {
    className: 'erp-calendar',
    locale: locale === 'es-ES' ? es : enUS,
    lang: locale,
    timeZone: 'UTC',
    today, startMonth, endMonth,
    defaultMonth: initialMonth,
    captionLayout: 'dropdown', navLayout: 'after',
    disabled: (date: Date) => Boolean(disabled || readOnly) || !isDateAllowed(toDateOnly(date), limits),
    autoFocus: props.autoFocus,
    labels: {
      labelDayButton: (date, modifiers) => [formatDay.format(date), modifiers.today ? t('dates.today') : '', modifiers.selected ? t('dates.selected') : ''].filter(Boolean).join(', '),
      labelNext: () => t('dates.nextMonth'),
      labelPrevious: () => t('dates.previousMonth'),
      labelMonthDropdown: () => t('dates.month'),
      labelYearDropdown: () => t('dates.year'),
      labelNav: () => t('dates.navigation'),
    },
  } satisfies Partial<DayPickerProps>

  if (props.mode === 'single') return <DayPicker {...common} mode="single" selected={selected}
    onSelect={date => props.onValueChange(date ? toDateOnly(date) : '')} />

  const end = parseDateOnly(props.value.end)
  return <DayPicker {...common} mode="range" selected={selected ? { from: selected, to: end } : undefined}
    excludeDisabled resetOnSelect onSelect={range => {
      const value = { start: range?.from ? toDateOnly(range.from) : '', end: range?.to ? toDateOnly(range.to) : '' }
      if (!value.end || isRangeAllowed(value, limits)) props.onValueChange(value)
    }} />
}
