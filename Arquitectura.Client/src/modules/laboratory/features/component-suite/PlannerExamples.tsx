import { useState } from 'react'
import { ResourcePlanner } from '@/shared/ui/resourcePlanner'
import type { PlannerAppointment } from '@/shared/utils/resourcePlanner'
import { SelectField } from '@/components/ui/fields'
import { t, useUiLocale } from '@/lib/uiText'

const range = {start:'2027-01-04',end:'2027-02-03'}
const fixture: PlannerAppointment[] = [
  {id:'9007199254740993',resourceId:'room-a',title:'DEMO-01',day:'2027-01-04',startMinute:540,endMinute:600},
  {id:'9007199254740995',resourceId:'room-a',title:'DEMO-02',day:'2027-01-04',startMinute:600,endMinute:660},
  {id:'9007199254740997',resourceId:'device-b',title:'DEMO-03',day:'2027-01-06',startMinute:570,endMinute:660},
  {id:'9007199254740999',resourceId:'room-b',title:'DEMO-04',day:'2027-01-08',startMinute:840,endMinute:930},
]

export function PlannerExamples() {
  useUiLocale()
  const [scope,setScope]=useState('A')
  return <>
    <p className="text-sm text-muted-foreground">{t('planner.demoNotice')}</p>
    <SelectField label={t('planner.scope')} value={scope} onChange={event=>setScope(event.target.value)}>
      <option value="A">A</option><option value="B">B</option>
    </SelectField>
    <PlannerDemo key={scope} initial={scope==='A'?fixture:[]}/>
  </>
}

function PlannerDemo({initial}:{initial:PlannerAppointment[]}) {
  const [appointments,setAppointments]=useState(initial)
  const [readOnly,setReadOnly]=useState(false)
  const [canEdit,setCanEdit]=useState(true)
  const [status,setStatus]=useState<'ready'|'loading'|'error'>('ready')
  const resources=[{id:'room-a',label:t('planner.roomA')},{id:'room-b',label:t('planner.roomB')},{id:'device-b',label:t('planner.device')}]
  return <div className="min-w-0 space-y-4">
    <SelectField label={t('suite.dataState')} value={status} onChange={event=>{
      const value=event.target.value
      if(value==='ready'||value==='loading'||value==='error')setStatus(value)
    }}>
      <option value="ready">{t('suite.normal')}</option><option value="loading">{t('suite.loading')}</option><option value="error">{t('suite.error')}</option>
    </SelectField>
    <div className="flex flex-wrap gap-3 text-sm">
      <label className="flex items-center gap-2"><input type="checkbox" checked={canEdit} onChange={event=>setCanEdit(event.target.checked)}/>{t('planner.allowEdit')}</label>
      <label className="flex items-center gap-2"><input type="checkbox" checked={readOnly} onChange={event=>setReadOnly(event.target.checked)}/>{t('suite.locked')}</label>
    </div>
    <ResourcePlanner resources={resources} appointments={appointments} range={range} onChange={setAppointments}
      createId={()=>crypto.randomUUID()} canEdit={canEdit} readOnly={readOnly} status={status}/>
  </div>
}
