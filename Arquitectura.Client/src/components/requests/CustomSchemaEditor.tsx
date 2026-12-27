import { useEffect,useLayoutEffect,useId,useRef,useState } from 'react'
import { Button } from '@/components/ui/button'
import { PendingButton } from '@/components/ui/pending-button'
import { SelectField, TextField } from '@/components/ui/fields'
import { FormStatusMessage,type FormStatus } from '@/components/common'
import { useOrganizationScope } from '@/components/organizations/organizationScope'
import { t,useUiLocale,type UiTextKey } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import { labRequestsApi,type CustomFieldDefinition,type CustomFieldSchema,type CustomFieldType,type CustomFieldOption } from '@/services/labRequestsApi'
import type { OrganizationFailure } from '@/services/organizationsApi'

type EditorError={key:UiTextKey;problem?:OrganizationFailure['error']}
export function CustomSchemaEditor({onCancel,onSuccess,onStatusChange,requestLeave}:{onCancel:()=>void;onSuccess:()=>void;onStatusChange:(status:FormStatus)=>void;requestLeave:(action:()=>void)=>void}){
  useUiLocale();const scope=useOrganizationScope();const [schema,setSchema]=useState<CustomFieldSchema|null>(null)
  const [selected,setSelected]=useState<string|null>(null);const [attempt,setAttempt]=useState(0);const [failure,setFailure]=useState<EditorError|null>(null)
  useEffect(()=>{
    const controller=new AbortController();let active=true
    async function read(){try{const result=await labRequestsApi.schema(scope,controller.signal,true);if(!active||!scope.isCurrent())return;if(result.ok)setSchema(result.value);else setFailure({key:'customFields.loadFailed',problem:result.error})}catch{if(active&&scope.isCurrent()&&!controller.signal.aborted)setFailure({key:'customFields.loadFailed'})}}
    void read();return()=>{active=false;controller.abort()}
  },[scope,attempt])
  const select=(id:string|null)=>requestLeave(()=>{onStatusChange({dirty:false,saving:false});setSelected(id)})
  if(failure)return <div className="min-w-0 space-y-3">
    <p role="alert" className="break-words rounded-md bg-destructive-muted p-3 text-sm text-destructive">{problemMessage(failure.problem,t(failure.key))}</p>
    <div className="flex flex-col gap-2 sm:flex-row sm:flex-wrap">
      <Button type="button" variant="outline" className="max-sm:min-h-11" onClick={()=>{setFailure(null);setAttempt(n=>n+1)}}>{t('labRequests.reload')}</Button>
      <Button type="button" variant="outline" className="max-sm:min-h-11" onClick={onCancel}>{t('common.close')}</Button>
    </div>
  </div>
  if(!schema)return <p role="status" className="text-sm text-muted-foreground">{t('labRequests.loading')}</p>
  const definition=schema.fields.find(field=>field.fieldId===selected)
  return <div className="min-w-0 space-y-4">
    <SelectField label={t('customFields.selectField')} fieldClassName="min-w-0" className="max-sm:min-h-11"
      value={selected??''} onChange={event=>select(event.target.value||null)}>
      <option value="">{t('customFields.newField')}</option>
      {schema.fields.map(field=><option key={field.fieldId} value={field.fieldId}>{field.label}{!field.isActive?` (${t('customFields.inactive')})`:''}</option>)}
    </SelectField>
    <SchemaDraft key={selected??'new'} schema={schema} definition={definition} onSuccess={onSuccess} onCancel={onCancel} onStatusChange={onStatusChange}/>
  </div>
}

const kinds:CustomFieldType[]=['text','decimal','boolean','date','enum']
function SchemaDraft({schema,definition,onCancel,onSuccess,onStatusChange}:{schema:CustomFieldSchema;definition?:CustomFieldDefinition;onCancel:()=>void;onSuccess:()=>void;onStatusChange:(status:FormStatus)=>void}){
  useUiLocale();const scope=useOrganizationScope();const prefix=useId();const operation=useRef<AbortController|null>(null)
  const initial={label:definition?.label??'',type:definition?.type??'text' as CustomFieldType,required:definition?.required??false,isActive:definition?.isActive??true,options:definition?.options??[]}
  const [label,setLabel]=useState(initial.label);const [type,setType]=useState(initial.type);const [required,setRequired]=useState(initial.required);const [isActive,setActive]=useState(initial.isActive);const [options,setOptions]=useState<CustomFieldOption[]>(initial.options)
  const [saving,setSaving]=useState(false);const [validate,setValidate]=useState(false);const [uncertain,setUncertain]=useState(false);const [failure,setFailure]=useState<EditorError|null>(null)
  const dirty=label!==initial.label||type!==initial.type||required!==initial.required||isActive!==initial.isActive||JSON.stringify(options)!==JSON.stringify(initial.options)
  useLayoutEffect(()=>{onStatusChange({dirty,saving})},[dirty,saving,onStatusChange]);useEffect(()=>()=>{operation.current?.abort()},[])
  const validLabel=label.trim().length>0&&label.length<=120
  const validOptions=type!=='enum'||(options.length>=1&&options.length<=20&&new Set(options.map(option=>option.code.toLowerCase())).size===options.length&&options.every(option=>/^[A-Za-z0-9][A-Za-z0-9_-]{0,31}$/.test(option.code)&&option.label.trim().length>0&&option.label.length<=120))
  const limit=!definition&&schema.fields.length>=32
  async function save(){
    if(operation.current||uncertain||limit||!scope.isCurrent())return
    setValidate(true);if(!validLabel||!validOptions)return
    const controller=new AbortController();operation.current=controller;setSaving(true);setFailure(null)
    try{const result=await labRequestsApi.saveField(scope,definition?.fieldId??null,{schemaVersion:schema.schemaVersion,label,type,required,isActive,options:type==='enum'?options:[]},controller.signal);if(!scope.isCurrent()||controller.signal.aborted)return
      if(!result.ok){if(result.error.kind==='invalidResponse'||(result.error.status??0)>=500){setUncertain(true);setFailure({key:'labRequests.saveUnconfirmed'})}else setFailure({key:'customFields.saveFailed',problem:result.error});return}
      onStatusChange({dirty:false,saving:false});onSuccess()
    }catch{if(scope.isCurrent()&&!controller.signal.aborted){setUncertain(true);setFailure({key:'labRequests.saveUnconfirmed'})}}
    finally{if(operation.current===controller){operation.current=null;if(scope.isCurrent()&&!controller.signal.aborted)setSaving(false)}}
  }
  const invalidOptions=validate&&!validOptions
  const optionsErrorId=prefix+'-options-error'
  return <form className="min-w-0 space-y-4 border-t pt-4" noValidate onSubmit={event=>{event.preventDefault();void save()}}>
    <fieldset disabled={saving||uncertain||limit} className="min-w-0 space-y-4">
      <div className="grid min-w-0 gap-4 sm:grid-cols-2">
        <TextField label={t('customFields.label')} fieldClassName="min-w-0" className="max-sm:min-h-11" value={label} maxLength={120}
          error={validate&&!validLabel?t('customFields.invalidDefinition'):undefined} onChange={event=>setLabel(event.target.value)}/>
        <SelectField label={t('customFields.type')} fieldClassName="min-w-0" className="max-sm:min-h-11"
          disabled={Boolean(definition)} value={type} onChange={event=>{setType(event.target.value as CustomFieldType);setOptions([])}}>
          {kinds.map(kind=><option value={kind} key={kind}>{t(`customFields.type.${kind}`)}</option>)}
        </SelectField>
        <label className="flex min-h-9 items-center gap-2 rounded-md bg-muted p-2 text-sm max-sm:min-h-11">
          <input type="checkbox" className="size-4 shrink-0 accent-primary focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2" checked={required}
            onChange={event=>setRequired(event.target.checked)}/>{t('customFields.required')}
        </label>
        {definition&&<label className="flex min-h-9 items-center gap-2 rounded-md bg-muted p-2 text-sm max-sm:min-h-11">
          <input type="checkbox" className="size-4 shrink-0 accent-primary focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2" checked={isActive}
            onChange={event=>setActive(event.target.checked)}/>{t('customFields.active')}
        </label>}
      </div>
      {type==='enum'&&<fieldset className="min-w-0 space-y-3 rounded-lg border p-3" aria-describedby={invalidOptions?optionsErrorId:undefined}>
        <legend className="px-1 text-sm font-medium">{t('customFields.options')}</legend>
        {options.map((option,index)=><div key={index} className="grid min-w-0 gap-3 border-b pb-3 sm:grid-cols-2">
          <TextField label={t('customFields.optionCode',{number:index+1})} id={`${prefix}-code-${index}`} fieldClassName="min-w-0"
            className="font-mono max-sm:min-h-11" disabled={Boolean(definition)} maxLength={32} value={option.code}
            onChange={event=>setOptions(items=>items.map((item,i)=>i===index?{...item,code:event.target.value}:item))}/>
          <TextField label={t('customFields.optionLabel',{number:index+1})} id={`${prefix}-label-${index}`} fieldClassName="min-w-0"
            className="max-sm:min-h-11" maxLength={120} value={option.label}
            onChange={event=>setOptions(items=>items.map((item,i)=>i===index?{...item,label:event.target.value}:item))}/>
          {!definition&&<Button type="button" variant="outline" className="h-auto whitespace-normal max-sm:min-h-11 sm:col-span-2 sm:justify-self-start"
            onClick={()=>setOptions(items=>items.filter((_,i)=>i!==index))}>{t('customFields.removeOption',{number:index+1})}</Button>}
        </div>)}
        {!definition&&<Button type="button" variant="outline" className="max-sm:min-h-11" disabled={options.length>=20}
          onClick={()=>setOptions(items=>[...items,{code:'',label:''}])}>{t('customFields.addOption')}</Button>}
        {invalidOptions&&<p id={optionsErrorId} role="alert" className="text-sm text-destructive">{t('customFields.invalidOptions')}</p>}
      </fieldset>}
      <p className="rounded-md bg-info-muted p-3 text-sm text-info">{t('customFields.constraints')}</p>
    </fieldset>
    {limit&&<p role="alert" className="rounded-md bg-warning-muted p-3 text-sm text-warning">{t('customFields.limit')}</p>}
    {failure&&<p role="alert" className={uncertain ? 'break-words rounded-md bg-warning-muted p-3 text-sm text-warning' : 'break-words rounded-md bg-destructive-muted p-3 text-sm text-destructive'}>
      {problemMessage(failure.problem,t(failure.key))}
    </p>}
    <FormStatusMessage dirty={dirty} saving={saving}/>
    <div className="flex flex-col gap-2 border-t pt-4 sm:flex-row sm:flex-wrap sm:justify-end">
      <Button type="button" variant="outline" disabled={saving} className="max-sm:min-h-11" onClick={onCancel}>{t('common.cancel')}</Button>
      <PendingButton type="submit" pending={saving} disabled={uncertain||limit} className="max-sm:min-h-11">{t('labRequests.save')}</PendingButton>
    </div>
  </form>
}
