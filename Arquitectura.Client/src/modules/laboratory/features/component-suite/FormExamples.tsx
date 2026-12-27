import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { Button } from '@/components/ui/button'
import { Checkbox } from '@/components/ui/checkbox'
import { TextField, SelectField, DecimalField } from '@/components/ui/fields'
import { Form, FormControl, FormDescription, FormField, FormItem, FormLabel, FormMessage } from '@/components/ui/form'
import { Input } from '@/components/ui/input'
import { FormStatusMessage } from '@/components/common/FormStatusMessage'
import { t } from '@/lib/uiText'

export function FormExamples() {
  const [name, setName] = useState('')
  const [category, setCategory] = useState('a')
  const [quantity, setQuantity] = useState('1,250')
  const [enabled, setEnabled] = useState(true)
  const [attempted, setAttempted] = useState(false)
  const [success, setSuccess] = useState(false)
  const form = useForm({ defaultValues: { adapter: '' } })
  function reset() {
    setName(''); setCategory('a'); setQuantity('1,250'); setEnabled(true); setAttempted(false); setSuccess(false); form.reset()
  }
  const dirty = Boolean(name || category !== 'a' || quantity !== '1,250' || !enabled || form.formState.isDirty)
  return <Form {...form}>
    <form className="min-w-0 space-y-3" noValidate onSubmit={event => {
      event.preventDefault(); setAttempted(true); setSuccess(false)
      void form.handleSubmit(() => { if (name.trim()) setSuccess(true) })(event)
    }}>
      <TextField label={t('suite.name')} hint={t('suite.nameHint')} value={name}
        onChange={event => { setName(event.target.value); setSuccess(false) }}
        error={attempted && !name.trim() ? t('suite.required') : undefined} required/>
      <div className="grid min-w-0 gap-3 sm:grid-cols-2">
        <SelectField label={t('suite.category')} value={category} onChange={event => { setCategory(event.target.value); setSuccess(false) }}>
          <option value="a">{t('suite.optionA')}</option><option value="b">{t('suite.optionB')}</option>
        </SelectField>
        <DecimalField label={t('suite.quantity')} value={quantity} hint={t('suite.quantityHint')}
          onValueChange={value => { setQuantity(value); setSuccess(false) }}/>
      </div>
      <label className="flex items-center gap-2 text-sm"><Checkbox checked={enabled} onCheckedChange={value => { setEnabled(value); setSuccess(false) }}/>{t('suite.enabled')}</label>
      <TextField label={t('suite.disabledField')} value={t('suite.locked')} disabled/>
      <FormField control={form.control} name="adapter" rules={{ required: 'i18n:suite.required' }} render={({ field }) =>
        <FormItem>
          <FormLabel>{t('suite.rhf')}</FormLabel>
          <FormControl hasDescription><Input {...field} onChange={event => { field.onChange(event); setSuccess(false) }} /></FormControl>
          <FormDescription>{t('suite.rhfHint')}</FormDescription>
          <FormMessage/>
        </FormItem>
      }/>
      <FormStatusMessage dirty={dirty && !success} saving={false}/>
      {success && <p role="status" className="text-sm text-success">{t('suite.valid')}</p>}
      <div className="flex flex-wrap gap-2">
        <Button type="submit">{t('suite.submit')}</Button>
        <Button type="button" variant="outline" onClick={reset}>{t('suite.reset')}</Button>
      </div>
    </form>
  </Form>
}
