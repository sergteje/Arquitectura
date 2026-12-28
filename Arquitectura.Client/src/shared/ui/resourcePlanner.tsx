import { useId, useRef, useState } from 'react'
import { CalendarDays, ChevronLeft, ChevronRight, Plus } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { DatePicker } from '@/components/ui/date-picker'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { SelectField, TextField } from '@/components/ui/fields'
import { Label } from '@/components/ui/label'
import { Skeleton } from '@/components/ui/skeleton'
import { t, useUiLocale, type UiTextKey } from '@/lib/uiText'
import { type DateRange, parseDateOnly } from '@/shared/utils/dateOnly'
import { type PlannerAppointment, type PlannerResource, type PlannerError, type PlannerView, plannerDates, plannerTimeText,
  parsePlannerTime, shiftPlannerDay, validatePlannerAppointment, validPlannerData, plannerLimits } from '@/shared/utils/resourcePlanner'
import { InlineFeedback, StatusBadge } from './operationalFeedback'

type Draft = { id?: string; resourceId: string; title: string; day: string; start: string; end: string }
const errorKey: Record<PlannerError, UiTextKey> = { invalid: 'planner.invalid', overlap: 'planner.overlap', capacity: 'planner.capacity' }
type PlannerProps = {
  resources: readonly PlannerResource[]
  appointments: readonly PlannerAppointment[]
  range: DateRange
  /** Caller owns stable IDs, authorization and any persistence. This view only
   * validates local data and presents a proposed complete, bounded snapshot. */
  onChange: (items: PlannerAppointment[]) => void
  createId: () => string
  canEdit: boolean
  readOnly?: boolean
  status?: 'ready' | 'loading' | 'error'
}

export function ResourcePlanner({ resources, appointments, range, onChange, createId, canEdit, readOnly = false, status = 'ready' }: PlannerProps) {
  const locale = useUiLocale()
  const dateId = useId()
  const errorId = useId()
  const returnFocus = useRef<HTMLElement | null>(null)
  const dateRef = useRef<HTMLInputElement>(null)
  const [day, setDay] = useState(range.start)
  const [view, setView] = useState<PlannerView>('week')
  const [resourceFilter, setResourceFilter] = useState('')
  const [draft, setDraft] = useState<Draft | null>(null)
  const [error, setError] = useState<PlannerError | null>(null)
  const [confirmation, setConfirmation] = useState(false)
  const [changed, setChanged] = useState(false)
  const valid = validPlannerData(resources, appointments, range)
  const dates = valid ? plannerDates(day, view, range) : []
  const visibleResources = resources.filter(resource => !resourceFilter || resource.id === resourceFilter)
  const editable = valid && status === 'ready' && canEdit && !readOnly
  const selected = draft?.id ? appointments.find(item => item.id === draft.id) : undefined
  const formatDay = (value: string) => new Intl.DateTimeFormat(locale, { weekday:'short', day:'numeric', month:'short', timeZone:'UTC' }).format(parseDateOnly(value)!)
  const items = (resourceId: string, value: string) => appointments.filter(item => item.resourceId === resourceId && item.day === value)
    .sort((a,b)=>a.startMinute - b.startMinute)
  const step = view === 'week' ? 7 : 1
  const previous = shiftPlannerDay(day, -step)
  const next = shiftPlannerDay(day, step)
  const previousDay = previous && previous < range.start ? range.start : previous
  const nextDay = next && next > range.end ? range.end : next
  const readOnlyMessage = readOnly || !canEdit
  const ready = status === 'ready' && valid
  const visibleCount = dates.reduce((count,date)=>count + visibleResources.reduce((sum,res)=>sum + items(res.id,date).length,0),0)

  function open(newDraft: Draft) {
    returnFocus.current = document.activeElement instanceof HTMLElement ? document.activeElement : null
    setError(null); setConfirmation(false); setDraft(newDraft); setChanged(false)
  }
  function newAppointment(date: string, resourceId: string) {
    if (!editable || appointments.length >= plannerLimits.appointments) return
    open({ day: date, resourceId, title:'', start:'09:00', end:'10:00' })
  }
  function showAppointment(item: PlannerAppointment) {
    open({ id:item.id, day:item.day, resourceId:item.resourceId, title:item.title, start:plannerTimeText(item.startMinute), end:plannerTimeText(item.endMinute) })
  }
  function changeDraft(next: Partial<Draft>) {
    if (!editable) return
    setDraft(old=>old ? {...old,...next} : null);setError(null);setConfirmation(false)
  }
  function save() {
    if (!editable || !draft) return
    const id = draft.id ?? createId()
    if ((!draft.id && appointments.some(item=>item.id===id)) || (draft.id && !selected)) { setError('invalid');return }
    const candidate: PlannerAppointment = { id, title:draft.title.trim(), day:draft.day, resourceId:draft.resourceId,
      startMinute:parsePlannerTime(draft.start) ?? -1, endMinute:parsePlannerTime(draft.end) ?? -1 }
    const failure = validatePlannerAppointment(candidate, appointments, resources, range)
    if (failure) {setError(failure); return}
    onChange(draft.id ? appointments.map(item=>item.id===draft.id ? candidate : item) : [...appointments,candidate])
    setDay(candidate.day)
    if(resourceFilter && resourceFilter !== candidate.resourceId)setResourceFilter(candidate.resourceId)
    setDraft(null);setChanged(true)
  }
  function cancelAppointment() {
    if (!editable || !selected || !confirmation) return
    onChange(appointments.filter(item=>item.id!==selected.id));setDraft(null);setChanged(true)
  }
  function close() {setDraft(null);setError(null);setConfirmation(false)}
  function restoreFocus(event: Event) {
    event.preventDefault()
    const target=returnFocus.current
    if(target?.isConnected && !target.matches(':disabled') && target.getClientRects().length)target.focus()
    else dateRef.current?.focus()
    returnFocus.current=null
  }

  function cell(resource: PlannerResource, date: string) {
    const scheduled=items(resource.id,date)
    return <div className="min-w-0 space-y-2">
      {scheduled.map(item=><Button key={item.id} type="button" variant="outline" aria-label={t('planner.openAppointment',{title:item.title,time:plannerTimeText(item.startMinute),end:plannerTimeText(item.endMinute),resource:resource.label,date:formatDay(date)})}
        className="h-auto min-h-11 w-full min-w-0 flex-col items-start gap-1 whitespace-normal border-l-4 border-l-primary bg-primary/5 p-2 text-left"
        onClick={()=>showAppointment(item)}>
        <span className="text-xs font-medium tabular-nums text-primary">{plannerTimeText(item.startMinute)}–{plannerTimeText(item.endMinute)}</span>
        <span className="max-w-full break-words text-sm">{item.title}</span>
      </Button>)}
      {!scheduled.length && <p className="text-xs text-muted-foreground">{t('planner.available')}</p>}
      {editable && <Button type="button" size="sm" variant="ghost" className="h-auto min-h-11 w-full whitespace-normal text-muted-foreground"
        disabled={appointments.length >= plannerLimits.appointments}
        aria-label={t('planner.addSlot',{resource:resource.label,date:formatDay(date)})} onClick={()=>newAppointment(date,resource.id)}>
        <Plus aria-hidden="true" className="size-4"/>{t('planner.add')}
      </Button>}
    </div>
  }

  return <div className="min-w-0 space-y-4">
    <div className="flex flex-wrap items-end gap-3">
      <div className="min-w-0 flex-1 space-y-1">
        <Label htmlFor={dateId}>{t('planner.day')}</Label>
        <DatePicker id={dateId} ref={dateRef} value={day} onValueChange={setDay} limits={{min:range.start,max:range.end}}
          calendarLabel={t('planner.calendar')} disabled={!ready}/>
      </div>
      <div className="flex gap-2">
        <Button type="button" variant="outline" size="icon" aria-label={t('planner.previous')} disabled={!ready || !previousDay || previousDay===day || (view==='week' && dates[0]===range.start)} onClick={()=>previousDay&&setDay(previousDay)}><ChevronLeft aria-hidden="true"/></Button>
        <Button type="button" variant="outline" size="icon" aria-label={t('planner.next')} disabled={!ready || !nextDay || nextDay===day || (view==='week' && dates[dates.length-1]===range.end)} onClick={()=>nextDay&&setDay(nextDay)}><ChevronRight aria-hidden="true"/></Button>
      </div>
      <SelectField label={t('planner.view')} value={view} disabled={!ready} onChange={event=>setView(event.target.value==='week'?'week':'day')}>
        <option value="day">{t('planner.dayView')}</option><option value="week">{t('planner.weekView')}</option>
      </SelectField>
      <SelectField label={t('planner.resourceFilter')} value={resourceFilter} disabled={!ready} onChange={event=>setResourceFilter(event.target.value)}>
        <option value="">{t('planner.allResources')}</option>{ready && resources.map(resource=><option key={resource.id} value={resource.id}>{resource.label}</option>)}
      </SelectField>
    </div>
    {status==='loading' ? <div role="status" aria-busy="true" className="space-y-2"><p>{t('planner.loading')}</p><Skeleton aria-hidden="true" className="h-24 w-full"/></div>
      : status==='error' ? <InlineFeedback tone="destructive" role="alert">{t('planner.failed')}</InlineFeedback>
      : !valid ? <InlineFeedback tone="destructive" role="alert">{t('planner.invalidData')}</InlineFeedback>
      : !dates.length || !visibleResources.length ? <InlineFeedback tone="warning" role="alert">{t('planner.invalid')}</InlineFeedback>
      : <>
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div className="flex min-w-0 flex-wrap items-center gap-2">
            <CalendarDays aria-hidden="true" className="size-5 text-primary"/>
            <p className="font-medium">{formatDay(dates[0])}{dates.length>1?' – '+formatDay(dates[dates.length-1]):''}</p>
            <StatusBadge tone="info">{t('planner.count',{count:visibleCount})}</StatusBadge>
          </div>
          {editable && <Button type="button" disabled={appointments.length>=plannerLimits.appointments}
            onClick={()=>newAppointment(day,visibleResources[0].id)}><Plus aria-hidden="true"/>{t('planner.create')}</Button>}
        </div>
        {readOnlyMessage && <InlineFeedback tone="neutral" role="status">{t('planner.readOnly')}</InlineFeedback>}
        {!visibleCount && <InlineFeedback tone="neutral" role="status">{t('planner.empty')}</InlineFeedback>}
        {changed && <InlineFeedback tone="success" role="status">{t('planner.changed')}</InlineFeedback>}
        {/* Native table desktop and readable list mobile. Hidden layout has no
          focusable controls in the accessibility tree. No drag-only interaction. */}
        <div className="hidden min-w-0 overflow-x-auto rounded-lg border lg:block">
          <table aria-label={t('planner.schedule')} className="w-full table-fixed border-collapse text-sm" style={{minWidth: 112 + dates.length*124}}>
            <thead><tr className="bg-muted/70"><th scope="col" className="w-28 border-b p-2 text-left">{t('planner.resource')}</th>
              {dates.map(date=><th key={date} scope="col" className="border-b border-l p-2 text-left font-semibold">{formatDay(date)}</th>)}</tr></thead>
            <tbody>{visibleResources.map(resource=><tr key={resource.id} className="align-top">
              <th scope="row" className="break-words border-b bg-muted/40 p-2 text-left font-medium">{resource.label}</th>
              {dates.map(date=><td key={date} className="border-b border-l p-2">{cell(resource,date)}</td>)}</tr>)}</tbody>
          </table>
        </div>
        <div className="min-w-0 space-y-3 lg:hidden">
          {dates.map(date=><section key={date} className="space-y-2 rounded-lg border p-3" aria-label={formatDay(date)}>
            <h4 className="font-semibold">{formatDay(date)}</h4><ul className="space-y-3">
              {visibleResources.map(resource=><li key={resource.id} className="space-y-1 border-t pt-2">
                <p className="text-sm font-medium">{resource.label}</p>{cell(resource,date)}
              </li>)}
            </ul>
          </section>)}
        </div>
      </>}
    {draft && ready && <Dialog open onOpenChange={open=>!open&&close()}>
      <DialogContent onCloseAutoFocus={restoreFocus}>
        <DialogHeader><DialogTitle>{draft.id?(editable?t('planner.edit'):t('planner.detail')):t('planner.create')}</DialogTitle>
          <DialogDescription>{t('planner.intervalHint')}</DialogDescription></DialogHeader>
        <form className="min-w-0 space-y-3" onSubmit={event=>{event.preventDefault();save()}}>
          <TextField label={t('planner.title')} value={draft.title} maxLength={plannerLimits.title} readOnly={!editable} required aria-invalid={error==='invalid'} aria-describedby={error?errorId:undefined} onChange={event=>changeDraft({title:event.target.value})}/>
          <SelectField label={t('planner.resource')} value={draft.resourceId} disabled={!editable} aria-invalid={Boolean(error)} aria-describedby={error?errorId:undefined} onChange={event=>changeDraft({resourceId:event.target.value})}>
            {resources.map(resource=><option key={resource.id} value={resource.id}>{resource.label}</option>)}
          </SelectField>
          <TextField label={t('planner.appointmentDay')} type="date" value={draft.day} min={range.start} max={range.end} readOnly={!editable} required aria-invalid={Boolean(error)} aria-describedby={error?errorId:undefined} onChange={event=>changeDraft({day:event.target.value})}/>
          <div className="grid min-w-0 grid-cols-2 gap-3">
            <TextField label={t('planner.start')} type="time" value={draft.start} readOnly={!editable} required aria-invalid={Boolean(error)} aria-describedby={error?errorId:undefined} onChange={event=>changeDraft({start:event.target.value})}/>
            <TextField label={t('planner.end')} type="time" value={draft.end} readOnly={!editable} required aria-invalid={Boolean(error)} aria-describedby={error?errorId:undefined} onChange={event=>changeDraft({end:event.target.value})}/>
          </div>
          {error && <div id={errorId}><InlineFeedback role="alert" tone="destructive">{t(errorKey[error])}</InlineFeedback></div>}
          {confirmation && <InlineFeedback role="alert" tone="warning">{t('planner.confirmCancel')}</InlineFeedback>}
          <div className="flex flex-wrap justify-end gap-2">
            {editable && draft.id && <Button type="button" variant="outline" onClick={()=>confirmation?cancelAppointment():setConfirmation(true)}>
              {t(confirmation?'planner.confirmAction':'planner.cancelAppointment')}
            </Button>}
            <Button type="button" variant="outline" onClick={close}>{t('planner.close')}</Button>
            {editable && <Button type="submit">{t('planner.save')}</Button>}
          </div>
        </form>
      </DialogContent>
    </Dialog>}
  </div>
}
