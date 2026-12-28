import { useId, useRef, useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { Copy, Search } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { DecimalField, SwitchField, Textarea, TextareaField, TextField } from '@/components/ui/fields'
import { RadioGroup, ToggleGroup } from '@/components/ui/choice-groups'
import { Form, FormControl, FormDescription, FormField, FormItem, FormLabel, FormMessage } from '@/components/ui/form'
import { RemoteRecordLookup } from '@/components/common/RemoteRecordLookup'
import { InlineFeedback } from '@/shared/ui/operationalFeedback'
import { t, useUiLocale } from '@/lib/uiText'

const records = ['DEMO-01', 'DEMO-02', 'DEMO-03']
const noteLimit = 120
const noteSchema = z.object({ note: z.string().refine(value => value.trim().length > 0, 'i18n:suite.fields.noteRequired')
  .max(noteLimit, 'i18n:suite.fields.noteLimit') })

export function FieldControlExamples() {
  useUiLocale()
  const lookupId = useId()
  const lookupButton = useRef<HTMLButtonElement>(null)
  const [amount, setAmount] = useState('9007199254740993,1250')
  const [discount, setDiscount] = useState('12,50')
  const [quantity, setQuantity] = useState('3,250')
  const [reference, setReference] = useState(records[0])
  const [lookupOpen, setLookupOpen] = useState(false)
  const [copyState, setCopyState] = useState<'success' | 'error' | null>(null)
  const [enabled, setEnabled] = useState(true)
  const [radio, setRadio] = useState('material')
  const [toggles, setToggles] = useState(['details'])
  const [saved, setSaved] = useState(false)
  const form = useForm<z.output<typeof noteSchema>>({ resolver: zodResolver(noteSchema), defaultValues: { note: '' } })

  async function copyReference() {
    try {
      await navigator.clipboard.writeText(reference)
      setCopyState('success')
    } catch {
      setCopyState('error')
    }
  }

  return <>
    <div className="grid min-w-0 gap-3 sm:grid-cols-2">
      <DecimalField label={t('suite.fields.amount')} hint={t('suite.fields.exact')} fieldClassName="min-w-0"
        inputGroup={{ prefix: '€' }} value={amount} onValueChange={setAmount} required/>
      <DecimalField label={t('suite.fields.discount')} fieldClassName="min-w-0"
        inputGroup={{ suffix: '%' }} value={discount} onValueChange={setDiscount}/>
      <DecimalField label={t('suite.fields.quantity')} fieldClassName="min-w-0"
        inputGroup={{ suffix: t('suite.fields.units') }} value={quantity} onValueChange={setQuantity}/>
      <DecimalField label={t('suite.fields.disabledAmount')} fieldClassName="min-w-0"
        inputGroup={{ prefix: '€' }} value="0" onValueChange={() => {}} disabled/>
    </div>
    <div className="space-y-2">
      <TextField label={t('suite.fields.reference')} hint={t('suite.fields.referenceHint')} value={reference} readOnly
        fieldClassName="min-w-0" inputGroup={{ actions: <>
          <Button ref={lookupButton} type="button" variant="ghost" size="icon" className="h-8 w-8 max-sm:size-11"
            aria-label={t('suite.fields.lookup')} title={t('suite.fields.lookup')}
            aria-expanded={lookupOpen} aria-controls={lookupId} onClick={() => setLookupOpen(open => !open)}>
            <Search aria-hidden="true" className="size-4"/>
          </Button>
          <Button type="button" variant="ghost" size="icon" className="h-8 w-8 max-sm:size-11"
            aria-label={t('suite.fields.copy')} title={t('suite.fields.copy')} onClick={() => void copyReference()}>
            <Copy aria-hidden="true" className="size-4"/>
          </Button>
        </> }}/>
      <div id={lookupId} hidden={!lookupOpen}>
        {lookupOpen && <RemoteRecordLookup<string> sourceKey="suite-field-group" scopeKey="suite-local" getId={item => item} getLabel={item => item}
          loadPage={async ({ search, signal }) => {
            signal.throwIfAborted()
            return { items: records.filter(record => record.toLowerCase().includes(search.toLowerCase())), hasNextPage: false }
          }}
          onSelect={item => {
            setReference(item); setLookupOpen(false); setCopyState(null); lookupButton.current?.focus()
          }}/>}
      </div>
      {copyState && <InlineFeedback tone={copyState === 'success' ? 'success' : 'destructive'}
        role={copyState === 'success' ? 'status' : 'alert'}>{t(copyState === 'success' ? 'suite.fields.copied' : 'suite.fields.copyFailed')}</InlineFeedback>}
    </div>
    <TextareaField label={t('suite.fields.readonlyNotes')} value={t('suite.fields.noteExample')} readOnly fieldClassName="min-w-0"/>
    <SwitchField label={t('suite.fields.switch')} hint={t(enabled ? 'suite.fields.switchOn' : 'suite.fields.switchOff')}
      checked={enabled} onCheckedChange={setEnabled}/>
    <SwitchField label={t('suite.fields.disabledSwitch')} checked={false} onCheckedChange={() => {}} disabled/>
    <RadioGroup label={t('suite.fields.radio')} value={radio} onValueChange={setRadio} required options={[
      { value: 'material', label: t('suite.optionA') },
      { value: 'service', label: t('suite.optionB') },
      { value: 'locked', label: t('suite.disabled'), disabled: true },
    ]}/>
    <ToggleGroup label={t('suite.fields.toggles')} values={toggles} onValuesChange={setToggles} options={[
      { value: 'details', label: t('suite.fields.details') },
      { value: 'totals', label: t('suite.total') },
      { value: 'locked', label: t('suite.disabled'), disabled: true },
    ]}/>
    <Form {...form}>
      <form className="min-w-0 space-y-3 rounded-md border p-3" noValidate onSubmit={event => {
        setSaved(false)
        void form.handleSubmit(() => setSaved(true))(event)
      }}>
        <FormField control={form.control} name="note" render={({ field }) => <FormItem>
          <FormLabel>{t('suite.fields.note')}</FormLabel>
          <FormControl hasDescription>
            <Textarea {...field} required maxLength={noteLimit} onChange={event => { field.onChange(event); setSaved(false) }}/>
          </FormControl>
          <FormDescription>{t('suite.fields.noteCount', { count: field.value.length, max: noteLimit })}</FormDescription>
          <FormMessage/>
        </FormItem>}/>
        <div className="flex flex-wrap gap-2">
          <Button type="submit">{t('suite.submit')}</Button>
          <Button type="button" variant="outline" onClick={() => { form.reset(); setSaved(false) }}>{t('suite.reset')}</Button>
        </div>
        {saved && <InlineFeedback tone="success" role="status">{t('suite.valid')}</InlineFeedback>}
      </form>
    </Form>
  </>
}
