import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import { useOutletContext } from 'react-router-dom'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { FormActions } from '@/shared/ui/formActions'
import { InlineFeedback } from '@/shared/ui/operationalFeedback'
import { DocumentLineEditor } from '@/shared/components/document-lines/DocumentLineEditor'
import { checkDocument, maxDocumentLines, type DocumentLine } from '@/shared/components/document-lines/documentLineModel'
import { formatScaled } from '@/shared/utils/scaledDecimal'
import type { FormStatus } from '@/components/common/useFormLeaveGuard'
import { t, useUiLocale } from '@/lib/uiText'

type EditorGuard = {
  onStatusChange: (status: FormStatus) => void
  requestLeave: (action: () => void) => void
  clearLeave: () => void
  afterSave: (action: () => void) => void
}
const clean: FormStatus = { dirty: false, saving: false }
const sample = (): DocumentLine[] => Array.from({ length: maxDocumentLines }, (_, index) => ({
  id: 'initial-' + (index + 1), description: 'DEMO-' + (index + 1).toString().padStart(3, '0'),
  quantity: '1', price: '2,50', discount: '',
}))

/** Fixture-only dialog; the application shell remains the single navigation guard. */
export function DocumentLineExamples() {
  const locale = useUiLocale()
  const { onStatusChange, requestLeave, clearLeave, afterSave } = useOutletContext<EditorGuard>()
  const [saved, setSaved] = useState(sample)
  const [draft, setDraft] = useState(saved)
  const [open, setOpen] = useState(false)
  const [writable, setWritable] = useState(true)
  const active = useRef(false)
  const sequence = useRef(0)
  const cleanup = useRef({ onStatusChange, clearLeave })
  const dirty = JSON.stringify(draft) !== JSON.stringify(saved)
  const current = checkDocument(draft)
  const committed = checkDocument(saved)
  useLayoutEffect(() => { cleanup.current = { onStatusChange, clearLeave } }, [onStatusChange, clearLeave])
  useLayoutEffect(() => { if (open) onStatusChange({ dirty, saving: false }) }, [open, dirty, onStatusChange])
  useEffect(() => () => {
    if (active.current) { cleanup.current.onStatusChange(clean);cleanup.current.clearLeave() }
  }, [])

  function show() {
    active.current = true
    onStatusChange(clean)
    setDraft(saved)
    setOpen(true)
  }
  function close() {
    active.current = false
    clearLeave()
    onStatusChange(clean)
    setOpen(false)
  }
  const cancel = () => requestLeave(close)
  const total = committed.minor === null ? '—' : formatScaled(committed.minor.toString(), 2, locale === 'es-ES' ? ',' : '.') + ' EUR'

  return <div className="space-y-3">
    <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={writable} onChange={event => setWritable(event.target.checked)}/>{t('suite.lines.writable')}</label>
    <p className="text-sm text-muted-foreground" role="status">{t('suite.lines.saved', { count: saved.length, total })}</p>
    <div className="flex flex-wrap gap-2">
      <Dialog open={open} onOpenChange={next => {if (next) show();else cancel()}}>
        <DialogTrigger asChild><Button type="button" variant="outline">{t('suite.lines.open')}</Button></DialogTrigger>
        <DialogContent className="max-w-6xl">
          <DialogHeader><DialogTitle>{t('suite.lines.dialog')}</DialogTitle><DialogDescription>{t('suite.lines.rounding')}</DialogDescription></DialogHeader>
          <form noValidate className="min-w-0 space-y-3" onSubmit={event => {
            event.preventDefault()
            if (!writable || current.minor === null) {
              event.currentTarget.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus()
              return
            }
            setSaved(draft)
            afterSave(close)
          }}>
            <DocumentLineEditor lines={draft} writable={writable} onLines={setDraft}
              createId={() => 'added-' + (++sequence.current)} articlePresets={['DEMO-A', 'DEMO-B', 'DEMO-C']}/>
            {dirty && <InlineFeedback tone="warning" role="status">{t('forms.unsaved')}</InlineFeedback>}
            {!writable && <InlineFeedback tone="info" role="status">{t('suite.lines.readonly')}</InlineFeedback>}
            <FormActions secondaryLabel={t('suite.lines.close')} onSecondary={cancel} primary={writable ? { label: t('suite.lines.save'), pending: false } : undefined}/>
          </form>
        </DialogContent>
      </Dialog>
      <Button type="button" variant="ghost" disabled={!writable} onClick={() => setSaved(sample())}>{t('suite.lines.reset')}</Button>
    </div>
  </div>
}
