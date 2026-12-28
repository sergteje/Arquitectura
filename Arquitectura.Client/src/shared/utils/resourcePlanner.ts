import { isDateAllowed, parseDateOnly, toDateOnly, type DateRange } from './dateOnly'

export interface PlannerResource { id: string; label: string }
export interface PlannerAppointment {
  id: string
  resourceId: string
  title: string
  day: string
  startMinute: number
  endMinute: number
}
export type PlannerView = 'day' | 'week'
export type PlannerError = 'invalid' | 'overlap' | 'capacity'
export const plannerLimits = { resources: 8, appointments: 100, days: 31, title: 80 } as const

/** Calendar arithmetic in UTC noon preserves date-only semantics across DST;
 * appointment times are local wall-clock minutes, not timestamps. */
export function shiftPlannerDay(day: string, delta: number): string | undefined {
  const date = parseDateOnly(day)
  if (!date) return
  date.setUTCDate(date.getUTCDate() + delta)
  return toDateOnly(date)
}

export function validPlannerRange(range: DateRange): boolean {
  const start = parseDateOnly(range.start), end = parseDateOnly(range.end)
  return Boolean(start && end && end >= start && (end.getTime() - start.getTime()) / 86_400_000 < plannerLimits.days)
}

export function plannerDates(day: string, view: PlannerView, range: DateRange): string[] {
  if (!validPlannerRange(range) || !isDateAllowed(day, { min: range.start, max: range.end })) return []
  if (view === 'day') return [day]
  const weekday = parseDateOnly(day)!.getUTCDay()
  const monday = shiftPlannerDay(day, -(weekday + 6) % 7)!
  return Array.from({ length: 7 }, (_, index) => shiftPlannerDay(monday, index)!)
    .filter(value => value >= range.start && value <= range.end)
}

export function plannerTimeText(value: number): string {
  return `${String(Math.floor(value / 60)).padStart(2, '0')}:${String(value % 60).padStart(2, '0')}`
}

export function parsePlannerTime(value: string): number | undefined {
  if (!/^\d{2}:\d{2}$/.test(value)) return
  const [hours, minutes] = value.split(':').map(Number)
  return hours < 24 && minutes < 60 ? hours * 60 + minutes : undefined
}

/** Half-open interval [start,end): adjacent bookings are legal. Same resource,
 * same day only; editing excludes exactly the appointment being replaced. */
export function validatePlannerAppointment(candidate: PlannerAppointment, appointments: readonly PlannerAppointment[],
  resources: readonly PlannerResource[], range: DateRange): PlannerError | undefined {
  if (!candidate.id.trim() || !candidate.title.trim() || candidate.title.trim().length > plannerLimits.title
    || !resources.some(resource => resource.id === candidate.resourceId)
    || !isDateAllowed(candidate.day, { min: range.start, max: range.end })
    || !Number.isInteger(candidate.startMinute) || !Number.isInteger(candidate.endMinute)
    || candidate.startMinute < 0 || candidate.endMinute > 1439 || candidate.startMinute >= candidate.endMinute) return 'invalid'
  if (appointments.length >= plannerLimits.appointments && !appointments.some(item => item.id === candidate.id)) return 'capacity'
  if (appointments.some(item => item.id !== candidate.id && item.resourceId === candidate.resourceId && item.day === candidate.day
    && candidate.startMinute < item.endMinute && item.startMinute < candidate.endMinute)) return 'overlap'
}

export function validPlannerData(resources: readonly PlannerResource[], appointments: readonly PlannerAppointment[], range: DateRange) {
  return validPlannerRange(range) && resources.length > 0 && resources.length <= plannerLimits.resources
    && new Set(resources.map(resource => resource.id)).size === resources.length
    && resources.every(resource => resource.id.trim() && resource.label.trim())
    && appointments.length <= plannerLimits.appointments
    && new Set(appointments.map(item => item.id)).size === appointments.length
    && appointments.every(item => !validatePlannerAppointment(item, appointments, resources, range))
}
