import { useId } from 'react'
import { t, useUiLocale } from '@/lib/uiText'
import { Input } from '@/components/ui/input'
import { type CustomFieldSchema, type CustomValue, validateCustomValue } from '@/services/labRequestsApi'

export type CustomDraft = Record<string,CustomValue>
export function CustomValueFields({schema,values,onChange,disabled,showErrors}: {
  schema:CustomFieldSchema; values:CustomDraft; onChange:(id:string,value:CustomValue)=>void; disabled:boolean; showErrors:boolean
}) {
  useUiLocale()
  const prefix=useId()
  if(!schema.fields.length)return null
  return <fieldset className="space-y-3 rounded border p-3" disabled={disabled}>
    <legend className="font-medium px-1">{t('customFields.title')}</legend>
    {schema.fields.map(field=>{
      const id=`${prefix}-${field.fieldId}`;const value=values[field.fieldId]??null
      const invalid=showErrors&&!validateCustomValue(field,value)
      return <div key={field.fieldId} className="space-y-1">
        <label htmlFor={id} className="text-sm font-medium">{field.label}{field.required&&' *'}</label>
        {field.type==='boolean'||field.type==='enum'?
          <select id={id} className="w-full rounded border bg-background p-2 text-sm" value={value===null?'':String(value)} aria-invalid={invalid} aria-describedby={invalid?id+'-error':undefined}
            onChange={event=>onChange(field.fieldId,event.target.value===''?null:field.type==='boolean'?event.target.value==='true':event.target.value)}>
            <option value="">{t('customFields.unset')}</option>
            {field.type==='boolean'?<><option value="true">{t('customFields.yes')}</option><option value="false">{t('customFields.no')}</option></>:field.options.map(option=><option key={option.code} value={option.code}>{option.label}</option>)}
          </select>:
          <Input id={id} type={field.type==='date'?'date':'text'} inputMode={field.type==='decimal'?'decimal':undefined} maxLength={field.type==='text'?500:field.type==='decimal'?20:undefined}
            aria-invalid={invalid} aria-describedby={invalid?id+'-error':undefined} value={typeof value==='string'?value:''} onChange={event=>onChange(field.fieldId,event.target.value||null)} />}
        {field.type==='decimal'&&<p className="text-xs text-muted-foreground">{t('customFields.decimalHint')}</p>}
        {invalid&&<p id={id+'-error'} role="alert" className="text-sm text-destructive">{t('customFields.invalidValue')}</p>}
      </div>
    })}
  </fieldset>
}
