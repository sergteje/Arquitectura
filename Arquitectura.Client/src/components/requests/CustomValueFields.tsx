import { useId } from 'react'
import { t, useUiLocale } from '@/lib/uiText'
import { DecimalField, TextField, SelectField } from '@/components/ui/fields'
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
      const common = { id, label: field.label+(field.required?' *':''), required: field.required,
        fieldClassName: 'space-y-1', error: invalid?t('customFields.invalidValue'):undefined }

      if(field.type==='decimal')return <DecimalField key={field.fieldId} {...common}
        value={typeof value==='string'?value:''} maxLength={20} hint={t('customFields.decimalHint')}
        onValueChange={text=>onChange(field.fieldId,text||null)} />
      return field.type==='boolean'||field.type==='enum'?
        <SelectField key={field.fieldId} {...common} value={value===null?'':String(value)}
          onChange={event=>onChange(field.fieldId,event.target.value===''?null:field.type==='boolean'?event.target.value==='true':event.target.value)}>
          <option value="">{t('customFields.unset')}</option>
          {field.type==='boolean'?<><option value="true">{t('customFields.yes')}</option><option value="false">{t('customFields.no')}</option></>:field.options.map(option=><option key={option.code} value={option.code}>{option.label}</option>)}
        </SelectField>:
        <TextField key={field.fieldId} {...common} type={field.type==='date'?'date':'text'}
          maxLength={field.type==='text'?500:undefined}
          value={typeof value==='string'?value:''} onChange={event=>onChange(field.fieldId,event.target.value||null)} />
    })}
  </fieldset>
}
