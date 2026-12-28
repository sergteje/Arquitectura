import { useEffect, useLayoutEffect, useRef, useState, type FormEvent } from 'react'
import { useOutletContext } from 'react-router-dom'
import { Controller, useForm, useWatch, type FieldPath } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { Button } from '@/components/ui/button'
import { Checkbox } from '@/components/ui/checkbox'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Field, SelectField } from '@/components/ui/fields'
import { PendingButton } from '@/components/ui/pending-button'
import { WizardProgress } from '@/shared/ui/wizardProgress'
import { InlineFeedback } from '@/shared/ui/operationalFeedback'
import { isUiTextKey, t, useUiLocale, type UiTextKey } from '@/lib/uiText'
import type { FormStatus } from '@/components/common/useFormLeaveGuard'

const steps = ['source', 'validation', 'mapping', 'review', 'result'] as const
type Step = typeof steps[number]
const labels: Record<Step, UiTextKey> = {
  source: 'suite.wizard.source', validation: 'suite.wizard.validation', mapping: 'suite.wizard.mapping',
  review: 'suite.wizard.review', result: 'suite.wizard.result',
}
const samples = {
  materials: { name: 'DEMO-materiales.csv', count: 3, invalidRows: 0 },
  services: { name: 'DEMO-servicios.csv', count: 2, invalidRows: 0 },
  invalid: { name: 'DEMO-filas-invalidas.csv', count: 3, invalidRows: 1 },
} as const
const columns = ['code', 'description', 'amount'] as const
const columnLabels = { code: 'suite.wizard.columnCode', description: 'suite.wizard.columnDescription', amount: 'suite.wizard.columnAmount' } as const
const schema = z.object({
  source: z.string().refine((value): boolean => value === 'materials' || value === 'services' || value === 'invalid', 'i18n:suite.wizard.chooseSource'),
  validated: z.boolean().refine(value => value, 'i18n:suite.wizard.acceptValidation'),
  reference: z.string().refine((value): boolean => value === 'code' || value === 'description', 'i18n:suite.wizard.textColumn'),
  amount: z.string().refine((value): boolean => value === 'amount', 'i18n:suite.wizard.numericColumn'),
  confirmed: z.boolean().refine(value => value, 'i18n:suite.wizard.acceptReview'),
})
type Values = z.infer<typeof schema>
const initial: Values = { source: '', validated: false, reference: '', amount: '', confirmed: false }
const stepFields: Record<Exclude<Step, 'result'>, FieldPath<Values>[]> = {
  source: ['source'], validation: ['validated'], mapping: ['reference', 'amount'], review: ['confirmed'],
}
type EditorGuard = {
  onStatusChange: (status: FormStatus) => void
  requestLeave: (action: () => void) => void
  clearLeave: () => void
  afterSave: (action: () => void) => void
}
const clean: FormStatus = { dirty: false, saving: false }
function fieldError(message?: string) {
  const key = message?.startsWith('i18n:') ? message.slice(5) : ''
  return isUiTextKey(key) ? t(key) : message
}

/** One local, fictional import flow. The application shell owns the single leave blocker. */
export function WizardExamples() {
  useUiLocale()
  const { onStatusChange, requestLeave, clearLeave, afterSave } = useOutletContext<EditorGuard>()
  const form = useForm<Values>({ resolver: zodResolver(schema), defaultValues: initial, mode: 'onSubmit' })
  const { control, trigger, setValue, reset, getValues, formState: { isDirty } } = form
  const values = useWatch({ control })
  const [open, setOpen] = useState(false)
  const [step, setStep] = useState<Step>('source')
  const [saving, setSaving] = useState(false)
  const [failed, setFailed] = useState(false)
  const [simulateFailure, setSimulateFailure] = useState(false)
  const active = useRef(false)
  const submitting = useRef(false)
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null)
  const heading = useRef<HTMLHeadingElement>(null)
  const retryFocus = useRef<HTMLButtonElement>(null)
  const cleanup = useRef({ onStatusChange, clearLeave })
  useLayoutEffect(() => { cleanup.current = { onStatusChange, clearLeave } }, [onStatusChange, clearLeave])
  useLayoutEffect(() => {
    if (open) onStatusChange({ dirty: step !== 'result' && isDirty, saving })
  }, [open, step, isDirty, saving, onStatusChange])
  useLayoutEffect(() => { if (open) heading.current?.focus() }, [open, step])
  useLayoutEffect(() => { if (failed) retryFocus.current?.focus() }, [failed])
  useEffect(() => () => {
    if (timer.current !== null) clearTimeout(timer.current)
    if (active.current) { cleanup.current.onStatusChange(clean); cleanup.current.clearLeave() }
    active.current = false
  }, [])

  function start() {
    active.current = true
    submitting.current = false
    setStep('source'); reset(initial); setFailed(false); setSaving(false); setSimulateFailure(false)
    onStatusChange(clean); setOpen(true)
  }
  function close() {
    active.current = false
    clearLeave(); onStatusChange(clean); setOpen(false)
  }
  function cancel() {
    if (!submitting.current) requestLeave(close)
  }
  function back() {
    if (submitting.current) return
    if (step === 'review') setValue('confirmed', false, { shouldDirty: true })
    setFailed(false)
    setStep(steps[Math.max(0, steps.indexOf(step) - 1)])
  }
  function invalidateReview() {
    setValue('confirmed', false, { shouldDirty: true })
    setFailed(false)
  }
  async function advance(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (submitting.current || step === 'result' || (step === 'validation' && sample?.invalidRows)) return
    submitting.current = true
    try {
      const valid = await trigger(step === 'review' ? undefined : stepFields[step], { shouldFocus: true })
      if (!valid || !active.current) return
      if (step !== 'review') { setStep(steps[steps.indexOf(step) + 1]); return }
      const shouldFail = simulateFailure && !failed
      setFailed(false); setSaving(true); onStatusChange({ dirty: true, saving: true })
      // A deliberately local asynchronous operation. Nothing is written or transmitted.
      timer.current = setTimeout(() => {
        timer.current = null
        if (!active.current) return
        submitting.current = false; setSaving(false)
        if (shouldFail) { setFailed(true); return }
        reset(getValues())
        afterSave(() => setStep('result'))
      }, 1200)
    } finally {
      if (timer.current === null) submitting.current = false
    }
  }

  const sample = values.source === 'materials' || values.source === 'services' || values.source === 'invalid' ? samples[values.source] : undefined
  const columnName = (value: string | undefined) => columns.find(column => column === value)
  const reference = columnName(values.reference)
  const amount = columnName(values.amount)
  const progress = steps.map(id => ({ id, label: t(labels[id]) }))
  const checkbox = (name: 'validated' | 'confirmed', label: UiTextKey) => <Controller control={control} name={name}
    render={({ field, fieldState }) => <Field label={t(label)} error={fieldError(fieldState.error?.message)} fieldClassName="grid grid-cols-[auto_1fr] items-start gap-x-3 gap-y-1 space-y-0 [&>label]:col-start-2 [&>label]:row-start-1 [&>p]:col-start-2"
      labelClassName="min-h-11 cursor-pointer py-2 leading-normal sm:min-h-9">
      {attrs => <Checkbox className="col-start-1 row-start-1 mt-2.5" {...attrs} name={field.name} ref={field.ref} checked={field.value} onBlur={field.onBlur}
        onCheckedChange={value => { field.onChange(value); if (name === 'validated') invalidateReview() }} disabled={saving} required/>}
    </Field>}/>
  const mapping = (name: 'reference' | 'amount', label: UiTextKey) => <Controller control={control} name={name}
    render={({ field, fieldState }) => <SelectField {...field} label={t(label)} required error={fieldError(fieldState.error?.message)}
      onChange={event => { field.onChange(event.target.value); invalidateReview() }}>
      <option value="">{t('suite.wizard.chooseColumn')}</option>
      {columns.map(column => <option key={column} value={column}>{t(columnLabels[column])}</option>)}
    </SelectField>}/>

  return <Dialog open={open} onOpenChange={next => { if (next) start(); else cancel() }}>
    <DialogTrigger asChild><Button type="button" variant="outline">{t('suite.wizard.open')}</Button></DialogTrigger>
    <DialogContent className="max-w-3xl" onOpenAutoFocus={event => { event.preventDefault(); heading.current?.focus() }}>
      <DialogHeader>
        <DialogTitle>{t('suite.wizard.title')}</DialogTitle>
        <DialogDescription>{t('suite.wizard.localOnly')}</DialogDescription>
      </DialogHeader>
      <WizardProgress steps={progress} activeId={step} label={t('suite.wizard.steps')}/>
      <form noValidate onSubmit={event => void advance(event)} className="min-w-0 space-y-4">
        <h3 ref={heading} tabIndex={-1} className="font-semibold focus-visible:outline-2 focus-visible:outline-ring focus-visible:outline-offset-2">{t(labels[step])}</h3>
        {step === 'source' && <Controller control={control} name="source" render={({ field, fieldState }) =>
          <SelectField {...field} label={t('suite.wizard.sample')} required error={fieldError(fieldState.error?.message)}
            onChange={event => {
              if (event.target.value === field.value) return
              field.onChange(event.target.value)
              setValue('validated', false, { shouldDirty: true }); setValue('reference', '', { shouldDirty: true }); setValue('amount', '', { shouldDirty: true }); invalidateReview()
            }}>
            <option value="">{t('suite.wizard.chooseSource')}</option>
            {Object.entries(samples).map(([id, item]) => <option key={id} value={id}>{item.name}</option>)}
          </SelectField>}/>}
        {step === 'validation' && (sample?.invalidRows ?
          <InlineFeedback tone="destructive" role="alert">{t('suite.wizard.invalidRows', { count: sample.invalidRows, total: sample.count })}</InlineFeedback> : <>
            <InlineFeedback tone="success" role="status">{t('suite.wizard.validRows', { count: sample?.count ?? 0 })}</InlineFeedback>
            {checkbox('validated', 'suite.wizard.validationAck')}
          </>)}
        {step === 'mapping' && <div className="grid min-w-0 gap-4 sm:grid-cols-2">
          {mapping('reference', 'suite.wizard.referenceField')}
          {mapping('amount', 'suite.wizard.amountField')}
        </div>}
        {(step === 'review' || step === 'result') && <dl className="grid gap-3 rounded-lg border p-3 text-sm sm:grid-cols-2">
          <div><dt className="text-muted-foreground">{t('suite.wizard.sample')}</dt><dd className="break-all font-medium">{sample?.name}</dd></div>
          <div><dt className="text-muted-foreground">{t('suite.wizard.rowCount')}</dt><dd className="font-medium">{sample?.count}</dd></div>
          <div><dt className="text-muted-foreground">{t('suite.wizard.referenceField')}</dt><dd>{reference && t(columnLabels[reference])}</dd></div>
          <div><dt className="text-muted-foreground">{t('suite.wizard.amountField')}</dt><dd>{amount && t(columnLabels[amount])}</dd></div>
        </dl>}
        {step === 'review' && <>
          {checkbox('confirmed', 'suite.wizard.reviewAck')}
          <label className="flex items-center gap-2 text-sm"><Checkbox checked={simulateFailure} onCheckedChange={setSimulateFailure} disabled={saving || failed}/>{t('suite.wizard.simulateError')}</label>
          {saving && <InlineFeedback role="status" tone="info">{t('suite.wizard.pending')}</InlineFeedback>}
          {failed && <InlineFeedback role="alert" tone="destructive">{t('suite.wizard.error')}</InlineFeedback>}
        </>}
        {step === 'result' && <InlineFeedback role="status" tone="success">{t('suite.wizard.success', { count: sample?.count ?? 0 })}</InlineFeedback>}
        <DialogFooter className="border-t pt-4">
          {step === 'result' ? <Button type="button" onClick={close}>{t('suite.wizard.finish')}</Button> : <>
            <Button type="button" variant="ghost" onClick={cancel} disabled={saving}>{t('common.cancel')}</Button>
            {step !== 'source' && <Button type="button" variant="outline" onClick={back} disabled={saving}>{t('grid.previous')}</Button>}
            <PendingButton ref={retryFocus} type="submit" pending={saving} disabled={step === 'validation' && Boolean(sample?.invalidRows)} pendingLabel={t('suite.wizard.pending')}>
              {t(step !== 'review' ? 'grid.next' : failed ? 'common.retry' : 'suite.wizard.confirm')}
            </PendingButton>
          </>}
        </DialogFooter>
      </form>
    </DialogContent>
  </Dialog>
}
