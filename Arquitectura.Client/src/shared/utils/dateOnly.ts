/** Date-only wire values are calendar days, never timestamps. */
export type DateRange = { start: string; end: string }
export type DateLimits = {
  min?: string
  max?: string
  closed?: readonly DateRange[]
}

export function toDateOnly(date: Date): string {
  return `${String(date.getUTCFullYear()).padStart(4, '0')}-${String(date.getUTCMonth() + 1).padStart(2, '0')}-${String(date.getUTCDate()).padStart(2, '0')}`
}

export function parseDateOnly(value: string): Date | undefined {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value) || value.startsWith('0000-')) return
  const [year, month, day] = value.split('-').map(Number)
  const date = new Date(0)
  date.setUTCHours(12, 0, 0, 0)
  date.setUTCFullYear(year, month - 1, day)
  return toDateOnly(date) === value ? date : undefined
}

export function todayDateOnly(now = new Date()): string {
  return `${String(now.getFullYear()).padStart(4, '0')}-${String(now.getMonth() + 1).padStart(2, '0')}-${String(now.getDate()).padStart(2, '0')}`
}

export function isDateAllowed(value: string, limits: DateLimits = {}): boolean {
  return Boolean(parseDateOnly(value)) && (!limits.min || value >= limits.min)
    && (!limits.max || value <= limits.max)
    && !limits.closed?.some(({ start, end }) => value >= start && value <= end)
}

export function isRangeAllowed({ start, end }: DateRange, limits: DateLimits = {}): boolean {
  return isDateAllowed(start, limits) && isDateAllowed(end, limits) && start <= end
    && !limits.closed?.some(range => start <= range.end && end >= range.start)
}

/** Current month as calendar days in the user's local calendar, not UTC timestamps. */
export function monthDateRange(day: string): DateRange | undefined {
  const date = parseDateOnly(day)
  if (!date) return
  const start = `${day.slice(0, 7)}-01`
  date.setUTCMonth(date.getUTCMonth() + 1, 0)
  return { start, end: toDateOnly(date) }
}
