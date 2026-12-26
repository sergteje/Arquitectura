import { useEffect,useId,useRef,useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { FormStatusMessage, type FormStatus } from '@/components/common'
import { scopeGridFilters,gridQueryKeys } from '@/components/data-grid/adapters/query/gridQueryKeys'
import { useOrganizationScope } from '@/components/organizations/organizationScope'
import { t,useUiLocale,type UiTextKey } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import { canReadCustomFields,canWriteRequests,labRequestsApi,validateCustomValue,type CustomFieldSchema,type CustomValue,type LabRequest } from '@/services/labRequestsApi'
import type { OrganizationFailure } from '@/services/organizationsApi'
import { CustomValueFields,type CustomDraft } from './CustomValueFields'
import { LabRequestWorkflowActions,type WorkflowActionState } from './LabRequestWorkflowActions'
import { LabRequestTracePanel } from './LabRequestTracePanel'
import { LabRequestWorkflowHistory } from './LabRequestWorkflowHistory'
import type { WorkflowReceipt } from '@/services/labRequestWorkflowApi'

type EditorError={key:UiTextKey;problem?:OrganizationFailure['error']}
export interface EditorProps { id:string|null; onCancel:()=>void; onSuccess:()=>void; onStatusChange:(status:FormStatus)=>void }
type Loaded={record:LabRequest|null;schema:CustomFieldSchema|null}

/** Each opening fetches fresh detail+schema, no cached record from another lease. */
export function LabRequestEditor(props:EditorProps) {
  const {id}=props
  const locale=useUiLocale()
  const scope=useOrganizationScope();const client=useQueryClient();const [loaded,setLoaded]=useState<Loaded|null>(null)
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
        // Do not mix values from one schema revision with another schema definition.
        const custom = detail.value?.customFields
        if (detail.value && (schema.value?.fields.length ?? 0) > 0 && !custom) { setFailure({key:'customFields.schemaChanged'}); return }
        if(custom && custom.schemaVersion!==schema.value?.schemaVersion){setFailure({key:'customFields.schemaChanged'});return}
        if(custom && (custom.values.some(value=>!schema.value?.fields.some(field=>field.fieldId===value.fieldId))
          || schema.value?.fields.some(field=>!validateCustomValue(field,custom.values.find(value=>value.fieldId===field.fieldId)?.value??null)))){setFailure({key:'labRequests.loadFailed'});return}
        setLoaded({record:detail.value,schema:schema.value})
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
    void client.invalidateQueries(scopeGridFilters(scope,['lab-requests','audit']))
    void client.invalidateQueries(scopeGridFilters(scope,['lab-requests','history',value.requestId]))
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

function RequestDraft({id,loaded,onCancel,onSuccess,onStatusChange,onWorkflowCommitted,onWorkflowReload}:EditorProps&{loaded:Loaded;onWorkflowCommitted:(receipt:WorkflowReceipt)=>void;onWorkflowReload:()=>void}){
  const locale=useUiLocale();const scope=useOrganizationScope();const client=useQueryClient();const prefix=useId()
  const {record,schema}=loaded
  const writable=canWriteRequests(scope.permissions)&&(!record||record.state==='draft')
  const initial={subject:record?.subject??'',notes:record?.notes??'',lines:record?.lines.map(line=>line.text)??[''],values:Object.fromEntries(record?.customFields?.values.map(value=>[value.fieldId,value.value])??[]) as CustomDraft}
  const [subject,setSubject]=useState(initial.subject);const [notes,setNotes]=useState(initial.notes)
  const [lines,setLines]=useState(initial.lines);const [values,setValues]=useState(initial.values)
  const [saving,setSaving]=useState(false);const [validate,setValidate]=useState(false);const [failure,setFailure]=useState<EditorError|null>(null);const [uncertain,setUncertain]=useState(false)
  const operation=useRef<AbortController|null>(null)
  const [workflowState,setWorkflowState]=useState<WorkflowActionState>({pending:false,blocked:false})
  const dirty=writable&&(subject!==initial.subject||notes!==initial.notes||JSON.stringify(lines)!==JSON.stringify(initial.lines)||JSON.stringify(values)!==JSON.stringify(initial.values))
  useEffect(()=>{onStatusChange({dirty,saving:saving||workflowState.pending})},[dirty,saving,workflowState.pending,onStatusChange])
  useEffect(()=>()=>{operation.current?.abort()},[])
  const validSubject=subject.trim().length>0&&subject.length<=200
  const validLines=lines.length>=1&&lines.length<=50&&lines.every(line=>line.trim().length>0&&line.length<=200)
  const validFields=schema?.fields.every(field=>validateCustomValue(field,values[field.fieldId]??null))??true
  const valid=validSubject&&notes.length<=1000&&validLines&&validFields
  async function save(){
    if(!writable||operation.current||uncertain||workflowState.blocked||!scope.isCurrent())return
    setValidate(true);if(!valid)return
    const controller=new AbortController();operation.current=controller;setSaving(true);setFailure(null)
    try{
      const result=await labRequestsApi.save(scope,id,{subject,notes:notes||null,lines,...(record?{version:record.version}:{}),...(schema?{customFields:{schemaVersion:schema.schemaVersion,values:schema.fields.map(field=>({fieldId:field.fieldId,value:typeof values[field.fieldId]==='string'&&!(values[field.fieldId] as string).trim()?null:values[field.fieldId]??null}))}}:{})},controller.signal)
      if(!scope.isCurrent()||controller.signal.aborted)return
      if(!result.ok){
        // An invalid/failed transport receipt can conceal an already committed write.
        if(result.error.kind==='invalidResponse'||(result.error.status??0)>=500){setUncertain(true);setFailure({key:'labRequests.saveUnconfirmed'});return}
        setFailure({key:'labRequests.saveFailed',problem:result.error});return
      }
      void client.invalidateQueries(scopeGridFilters(scope,gridQueryKeys.all('LabRequests')))
      void client.invalidateQueries(scopeGridFilters(scope,['lab-requests','audit']))
      onStatusChange({dirty:false,saving:false});onSuccess()
    }catch{if(scope.isCurrent()&&!controller.signal.aborted){setUncertain(true);setFailure({key:'labRequests.saveUnconfirmed'})}}
    finally{if(operation.current===controller){operation.current=null;if(scope.isCurrent()&&!controller.signal.aborted)setSaving(false)}}
  }
  return <form className="space-y-4" noValidate onSubmit={event=>{event.preventDefault();void save()}}>
    {record&&<dl className="grid grid-cols-2 gap-2 text-sm">
      <dt>{t('labRequests.identifier')}</dt><dd className="break-all">{record.requestId}</dd>
      {record.documentNumber&&<><dt>{t('series.documentNumber')}</dt><dd>{record.documentNumber}</dd></>}
      <dt>{t('labRequests.state')}</dt><dd>{t(`labRequests.${record.state}`)}</dd>
      <dt>{t('labRequests.updated')}</dt><dd>{new Intl.DateTimeFormat(locale,{dateStyle:'medium',timeStyle:'short'}).format(new Date(record.updatedAtUtc))}</dd>
    </dl>}
    <fieldset disabled={!writable||saving||uncertain||workflowState.blocked} className="space-y-3">
      <div className="space-y-1"><label htmlFor={prefix+'-subject'} className="font-medium text-sm">{t('labRequests.subject')}</label><Input id={prefix+'-subject'} value={subject} maxLength={200} aria-invalid={validate&&!validSubject} onChange={event=>setSubject(event.target.value)} />{validate&&!validSubject&&<p role="alert" className="text-sm text-destructive">{t('labRequests.subjectInvalid')}</p>}</div>
      {scope.permissions.includes('requests.notes.read')&&<div className="space-y-1"><label htmlFor={prefix+'-notes'} className="font-medium text-sm">{t('labRequests.notes')}</label><textarea id={prefix+'-notes'} className="resize-y min-h-20 w-full rounded border bg-background p-2 text-sm" value={notes} maxLength={1000} onChange={event=>setNotes(event.target.value)}/></div>}
      <fieldset className="space-y-2 border rounded p-3"><legend className="font-medium px-1">{t('labRequests.lines')}</legend>
        {lines.map((line,index)=><div key={index} className="space-y-1"><label htmlFor={`${prefix}-line-${index}`} className="text-sm">{t('labRequests.line',{number:index+1})}</label><div className="flex gap-2"><Input id={`${prefix}-line-${index}`} value={line} maxLength={200} aria-invalid={validate&&!line.trim()} onChange={event=>setLines(previous=>previous.map((item,i)=>i===index?event.target.value:item))}/>{writable&&<Button type="button" variant="outline" disabled={lines.length<=1} onClick={()=>setLines(previous=>previous.filter((_,i)=>i!==index))}>{t('labRequests.removeLine',{number:index+1})}</Button>}</div></div>)}
        {validate&&!validLines&&<p role="alert" className="text-sm text-destructive">{t('labRequests.linesInvalid')}</p>}
        {writable&&<Button type="button" variant="outline" disabled={lines.length>=50} onClick={()=>setLines(previous=>[...previous,''])}>{t('labRequests.addLine')}</Button>}
      </fieldset>
      {schema&&<CustomValueFields schema={schema} values={values} disabled={!writable||saving||uncertain||workflowState.blocked} showErrors={validate} onChange={(fieldId,value:CustomValue)=>setValues(previous=>({...previous,[fieldId]:value}))}/>}
    </fieldset>
    {failure&&<p role="alert" className="text-sm text-destructive">{problemMessage(failure.problem,t(failure.key))}</p>}
    {record&&<LabRequestWorkflowActions record={record} disabled={dirty||saving||uncertain} dirty={dirty} onStateChange={setWorkflowState} onCommitted={onWorkflowCommitted} onReload={onWorkflowReload}/>}
    <FormStatusMessage dirty={dirty} saving={saving||workflowState.pending}/>
    <div className="flex justify-end gap-2"><Button type="button" variant="outline" disabled={saving||workflowState.pending} onClick={onCancel}>{t(writable?'common.cancel':'common.close')}</Button>{writable&&<Button type="submit" disabled={saving||uncertain||workflowState.blocked}>{t('labRequests.save')}</Button>}</div>
  </form>
}
