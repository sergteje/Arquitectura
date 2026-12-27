import { useEffect,useLayoutEffect,useId,useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { PendingButton } from '@/components/ui/pending-button'
import { Label } from '@/components/ui/label'
import { Button } from '@/components/ui/button'
import { TextField } from '@/components/ui/fields'
import { FormStatusMessage, type FormStatus } from '@/components/common'
import { scopeGridFilters,gridQueryKeys } from '@/components/data-grid/adapters/query/gridQueryKeys'
import { useOrganizationScope, useScopedOperation } from '@/components/organizations/organizationScope'
import { t,useUiLocale,type UiTextKey } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import { canReadCustomFields,canWriteRequests,labRequestsApi,type CustomValue } from '@/services/labRequestsApi'
import type { OrganizationFailure } from '@/services/organizationsApi'
import { RequestLinesEditor } from './RequestLinesEditor'
import type { DraftLine } from './linePricing'
import { initialRequestDraft, isRequestDraftDirty, loadedDraftFailure, prepareRequestDraft, type LoadedRequest } from './requestDraftModel'
import { CustomValueFields } from './CustomValueFields'
import { LabRequestWorkflowActions,type WorkflowActionState } from './LabRequestWorkflowActions'
import { LabRequestWorkflowHistory } from './LabRequestWorkflowHistory'
import { LabRequestTracePanel } from './LabRequestTracePanel'
import type { WorkflowReceipt } from '@/services/labRequestWorkflowApi'

type EditorError={key:UiTextKey;problem?:OrganizationFailure['error']}
export interface EditorProps { id:string|null; onCancel:()=>void; onSuccess:()=>void; onStatusChange:(status:FormStatus)=>void }

/** Each opening fetches fresh detail+schema, no cached record from another lease. */
export function LabRequestEditor(props:EditorProps) {
  const {id}=props
  const locale=useUiLocale()
  const scope=useOrganizationScope();const client=useQueryClient();const [loaded,setLoaded]=useState<LoadedRequest|null>(null)
  const [receipt,setReceipt]=useState<WorkflowReceipt|null>(null)
  const [failure,setFailure]=useState<EditorError|null>(null);const [attempt,setAttempt]=useState(0)
  useEffect(()=>{
    const controller=new AbortController();let active=true
    async function read(){
      try {
        const detail=id===null?{ok:true as const,value:null}:await labRequestsApi.get(scope,id,controller.signal)
        if(!active||!scope.isCurrent())return
        if(!detail.ok){setFailure({key:'labRequests.loadFailed',problem:detail.error});return}
        const schema=canReadCustomFields(scope.permissions)?await labRequestsApi.schema(scope,controller.signal):{ok:true as const,value:null}
        if(!active||!scope.isCurrent())return
        if(!schema.ok){setFailure({key:'labRequests.loadFailed',problem:schema.error});return}
        const next = { record: detail.value, schema: schema.value }
        const invalid = loadedDraftFailure(next)
        if (invalid) { setFailure({ key: invalid }); return }
        setLoaded(next)
      }catch{if(active&&scope.isCurrent()&&!controller.signal.aborted)setFailure({key:'labRequests.loadFailed'})}
    }
    void read();return()=>{active=false;controller.abort()}
  },[scope,id,attempt])
  function reloadDetail(){
    if(!scope.isCurrent())return
    props.onStatusChange({dirty:false,saving:false})
    setFailure(null);setLoaded(null);setAttempt(n=>n+1)
  }
  function committed(value:WorkflowReceipt){
    if(!scope.isCurrent())return
    setReceipt(value)
    void client.invalidateQueries(scopeGridFilters(scope,gridQueryKeys.all('LabRequests')))
    void client.invalidateQueries(scopeGridFilters(scope,['lab-requests','history',value.requestId]))
    void client.invalidateQueries(scopeGridFilters(scope,['lab-requests','audit']))
    reloadDetail()
  }
  if(failure)return <div className="min-w-0 space-y-3">
    <p role="alert" className="break-words rounded-md bg-destructive-muted p-3 text-sm text-destructive">{problemMessage(failure.problem,t(failure.key))}</p>
    <div className="flex flex-col gap-2 sm:flex-row sm:flex-wrap">
      <Button type="button" variant="outline" className="max-sm:min-h-11" onClick={reloadDetail}>{t('labRequests.reload')}</Button>
      <Button type="button" variant="outline" className="max-sm:min-h-11" onClick={props.onCancel}>{t('common.close')}</Button>
    </div>
  </div>
  if(!loaded)return <p role="status" className="text-sm text-muted-foreground">{t('labRequests.loading')}</p>
  const workflowProjection=loaded.record&&[loaded.record.canSubmit,loaded.record.canApprove,loaded.record.canReject,loaded.record.canExecute].some(flag=>typeof flag==='boolean')
  return <>
    {receipt&&<p role="status" className="rounded-md bg-success-muted p-3 text-sm text-success">{t('workflow.receipt',{state:t(`labRequests.${receipt.state}`),time:new Intl.DateTimeFormat(locale,{dateStyle:'medium',timeStyle:'short'}).format(new Date(receipt.occurredAtUtc))})}</p>}
    <RequestDraft {...props} loaded={loaded} onWorkflowCommitted={committed} onWorkflowReload={()=>{setReceipt(null);reloadDetail()}}/>
    {workflowProjection&&loaded.record&&<LabRequestWorkflowHistory requestId={loaded.record.requestId}/>}
    {loaded.record&&<LabRequestTracePanel key={loaded.record.version} record={loaded.record}/>}
  </>
}

function RequestDraft({id,loaded,onCancel,onSuccess,onStatusChange,onWorkflowCommitted,onWorkflowReload}:EditorProps&{loaded:LoadedRequest;onWorkflowCommitted:(receipt:WorkflowReceipt)=>void;onWorkflowReload:()=>void}){
  const locale=useUiLocale();const scope=useOrganizationScope();const client=useQueryClient();const prefix=useId()
  const {record,schema}=loaded
  const writable=canWriteRequests(scope.permissions)&&(!record||record.state==='draft')
  const initial = initialRequestDraft(record)
  const [subject,setSubject]=useState(initial.subject);const [notes,setNotes]=useState(initial.notes)
  const [lines,setLines]=useState<DraftLine[]>(initial.lines);const [currency,setCurrency]=useState(initial.currency);const [values,setValues]=useState(initial.values)
  const [validate,setValidate]=useState(false);const [failure,setFailure]=useState<EditorError|null>(null);const [uncertain,setUncertain]=useState(false)
  const operation = useScopedOperation(scope)
  const saving = operation.pending
  const [workflowState,setWorkflowState]=useState<WorkflowActionState>({pending:false,blocked:false})
  const draft = { subject, notes, lines, currency, values }
  const dirty = writable && isRequestDraftDirty(initial, draft)
  useLayoutEffect(()=>{onStatusChange({dirty,saving:saving||workflowState.pending})},[dirty,saving,workflowState.pending,onStatusChange])
  const { validSubject, payload } = prepareRequestDraft(draft, loaded)
  async function save(){
    if(!writable||uncertain||workflowState.blocked||!scope.isCurrent())return
    setValidate(true)
    if (!payload) return
    const signal = operation.start()
    if (!signal) return
    setFailure(null)
    try{
      const result = await labRequestsApi.save(scope, id, payload, signal)
      if (!operation.current(signal)) return
      if(!result.ok){
        // An invalid/failed transport receipt can conceal an already committed write.
        if(result.error.kind==='invalidResponse'||(result.error.status??0)>=500){setUncertain(true);setFailure({key:'labRequests.saveUnconfirmed'});return}
        setFailure({key:'labRequests.saveFailed',problem:result.error});return
      }
      void client.invalidateQueries(scopeGridFilters(scope,gridQueryKeys.all('LabRequests')))
      void client.invalidateQueries(scopeGridFilters(scope,['lab-requests','audit']))
      onStatusChange({dirty:false,saving:false});onSuccess()
    }catch{if(operation.current(signal)){setUncertain(true);setFailure({key:'labRequests.saveUnconfirmed'})}}
    finally{operation.finish(signal)}
  }
  const stateClass = record?.state === 'rejected' ? 'bg-destructive-muted text-destructive'
    : record?.state === 'approved' || record?.state === 'executed' ? 'bg-success-muted text-success'
    : record?.state === 'submitted' ? 'bg-info-muted text-info' : 'bg-muted text-muted-foreground'

  return <form className="min-w-0 space-y-4" noValidate onSubmit={event=>{event.preventDefault();void save()}}>
    {record&&<dl className="grid min-w-0 gap-4 rounded-lg border bg-card p-4 text-sm sm:grid-cols-2">
      <div className="min-w-0 space-y-1">
        <dt className="text-[0.8125rem] text-muted-foreground">{t('labRequests.identifier')}</dt>
        <dd className="break-all font-mono">{record.requestId}</dd>
      </div>
      {record.documentNumber&&<div className="min-w-0 space-y-1">
        <dt className="text-[0.8125rem] text-muted-foreground">{t('series.documentNumber')}</dt>
        <dd className="break-all font-mono font-medium">{record.documentNumber}</dd>
      </div>}
      <div className="min-w-0 space-y-1">
        <dt className="text-[0.8125rem] text-muted-foreground">{t('labRequests.state')}</dt>
        <dd><span className={`inline-flex rounded-full px-2.5 py-1 text-xs font-medium ${stateClass}`}>{t(`labRequests.${record.state}`)}</span></dd>
      </div>
      <div className="min-w-0 space-y-1">
        <dt className="text-[0.8125rem] text-muted-foreground">{t('labRequests.updated')}</dt>
        <dd className="break-words font-medium tabular-nums">{new Intl.DateTimeFormat(locale,{dateStyle:'medium',timeStyle:'short'}).format(new Date(record.updatedAtUtc))}</dd>
      </div>
    </dl>}
    <fieldset disabled={!writable||saving||uncertain||workflowState.blocked} className="min-w-0 space-y-4">
      <TextField id={prefix+'-subject'} label={t('labRequests.subject')} fieldClassName="min-w-0" className="max-sm:min-h-11"
        required value={subject} maxLength={200} error={validate&&!validSubject?t('labRequests.subjectInvalid'):undefined}
        onChange={event=>setSubject(event.target.value)} />
      {scope.permissions.includes('requests.notes.read')&&<div className="min-w-0 space-y-1.5">
        <Label htmlFor={prefix+'-notes'}>{t('labRequests.notes')}</Label>
        <textarea id={prefix+'-notes'} className="min-h-24 w-full resize-y rounded-md border border-input bg-card p-3 text-sm focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-50"
          value={notes} maxLength={1000} onChange={event=>setNotes(event.target.value)}/>
      </div>}
      <RequestLinesEditor prefix={prefix} lines={lines} currency={currency} pricingLocked={!!record?.pricing} writable={writable}
        showErrors={validate} onLines={setLines} onCurrency={setCurrency}/>
      {schema&&<CustomValueFields schema={schema} values={values} disabled={!writable||saving||uncertain||workflowState.blocked} showErrors={validate}
        onChange={(fieldId,value:CustomValue)=>setValues(previous=>({...previous,[fieldId]:value}))}/>}
    </fieldset>
    {failure&&<p role="alert" className={uncertain ? 'break-words rounded-md bg-warning-muted p-3 text-sm text-warning' : 'break-words rounded-md bg-destructive-muted p-3 text-sm text-destructive'}>
      {problemMessage(failure.problem,t(failure.key))}
    </p>}
    {record&&<LabRequestWorkflowActions record={record} disabled={dirty||saving||uncertain} dirty={dirty} onStateChange={setWorkflowState} onCommitted={onWorkflowCommitted} onReload={onWorkflowReload}/>}
    <FormStatusMessage dirty={dirty} saving={saving||workflowState.pending}/>
    <div className="flex flex-col gap-2 border-t pt-4 sm:flex-row sm:flex-wrap sm:justify-end">
      <Button type="button" variant="outline" disabled={saving||workflowState.pending} className="max-sm:min-h-11" onClick={onCancel}>{t(writable?'common.cancel':'common.close')}</Button>
      {writable&&<PendingButton type="submit" pending={saving} disabled={uncertain||workflowState.blocked} className="max-sm:min-h-11">{t('labRequests.save')}</PendingButton>}
    </div>
  </form>
}
