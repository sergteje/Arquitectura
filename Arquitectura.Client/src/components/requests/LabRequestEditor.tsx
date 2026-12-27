import { useEffect,useLayoutEffect,useId,useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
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
  if(failure)return <div className="space-y-3"><p role="alert">{problemMessage(failure.problem,t(failure.key))}</p><Button type="button" variant="outline" onClick={reloadDetail}>{t('labRequests.reload')}</Button><Button type="button" variant="outline" onClick={props.onCancel}>{t('common.close')}</Button></div>
  if(!loaded)return <p role="status">{t('labRequests.loading')}</p>
  const workflowProjection=loaded.record&&[loaded.record.canSubmit,loaded.record.canApprove,loaded.record.canReject,loaded.record.canExecute].some(flag=>typeof flag==='boolean')
  return <>
    {receipt&&<p role="status" className="text-sm">{t('workflow.receipt',{state:t(`labRequests.${receipt.state}`),time:new Intl.DateTimeFormat(locale,{dateStyle:'medium',timeStyle:'short'}).format(new Date(receipt.occurredAtUtc))})}</p>}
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
  return <form className="space-y-4" noValidate onSubmit={event=>{event.preventDefault();void save()}}>
    {record&&<dl className="grid grid-cols-2 gap-2 text-sm">
      <dt>{t('labRequests.identifier')}</dt><dd className="break-all">{record.requestId}</dd>
      {record.documentNumber&&<><dt>{t('series.documentNumber')}</dt><dd>{record.documentNumber}</dd></>}
      <dt>{t('labRequests.state')}</dt><dd>{t(`labRequests.${record.state}`)}</dd>
      <dt>{t('labRequests.updated')}</dt><dd>{new Intl.DateTimeFormat(locale,{dateStyle:'medium',timeStyle:'short'}).format(new Date(record.updatedAtUtc))}</dd>
    </dl>}
    <fieldset disabled={!writable||saving||uncertain||workflowState.blocked} className="space-y-3">
      <TextField id={prefix+'-subject'} label={t('labRequests.subject')} fieldClassName="space-y-1"
        required value={subject} maxLength={200} error={validate&&!validSubject?t('labRequests.subjectInvalid'):undefined}
        onChange={event=>setSubject(event.target.value)} />
      {scope.permissions.includes('requests.notes.read')&&<div className="space-y-1"><label htmlFor={prefix+'-notes'} className="font-medium text-sm">{t('labRequests.notes')}</label><textarea id={prefix+'-notes'} className="resize-y min-h-20 w-full rounded border bg-background p-2 text-sm" value={notes} maxLength={1000} onChange={event=>setNotes(event.target.value)}/></div>}
      <RequestLinesEditor prefix={prefix} lines={lines} currency={currency} pricingLocked={!!record?.pricing} writable={writable}
        showErrors={validate} onLines={setLines} onCurrency={setCurrency}/>
      {schema&&<CustomValueFields schema={schema} values={values} disabled={!writable||saving||uncertain||workflowState.blocked} showErrors={validate} onChange={(fieldId,value:CustomValue)=>setValues(previous=>({...previous,[fieldId]:value}))}/>}
    </fieldset>
    {failure&&<p role="alert" className="text-sm text-destructive">{problemMessage(failure.problem,t(failure.key))}</p>}
    {record&&<LabRequestWorkflowActions record={record} disabled={dirty||saving||uncertain} dirty={dirty} onStateChange={setWorkflowState} onCommitted={onWorkflowCommitted} onReload={onWorkflowReload}/>}
    <FormStatusMessage dirty={dirty} saving={saving||workflowState.pending}/>
    <div className="flex justify-end gap-2"><Button type="button" variant="outline" disabled={saving||workflowState.pending} onClick={onCancel}>{t(writable?'common.cancel':'common.close')}</Button>{writable&&<Button type="submit" disabled={saving||uncertain||workflowState.blocked}>{t('labRequests.save')}</Button>}</div>
  </form>
}
