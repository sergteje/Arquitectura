import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import { useOutletContext } from 'react-router-dom'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { TextField } from '@/components/ui/fields'
import type { FormStatus } from '@/components/common/useFormLeaveGuard'
import { FormActions } from '@/shared/ui/formActions'
import { DetailTabs, DetailTabsContent, DetailTabsList, DetailTabsTrigger } from '@/shared/ui/detailTabs'
import { SectionDisclosure } from '@/shared/ui/sectionDisclosure'
import { InlineFeedback, StatusBadge } from '@/shared/ui/operationalFeedback'
import { t, useUiLocale } from '@/lib/uiText'

type EditorGuard = {
  onStatusChange: (status: FormStatus) => void
  requestLeave: (action: () => void) => void
  clearLeave: () => void
  afterSave: (action: () => void) => void
}
const clean: FormStatus = { dirty: false, saving: false }

/** Disposable record fixture. It reuses the shell's one dirty guard and never calls an API. */
export function SheetExamples() {
  useUiLocale()
  const { onStatusChange, requestLeave, clearLeave, afterSave } = useOutletContext<EditorGuard>()
  const [open, setOpen] = useState(false)
  const [canEdit, setCanEdit] = useState(true)
  const [canReadDocuments, setCanReadDocuments] = useState(true)
  const [saved, setSaved] = useState('DEMO-397')
  const [draft, setDraft] = useState(saved)
  const [attempted, setAttempted] = useState(false)
  const [tab, setTab] = useState('general')
  const [lineDetails, setLineDetails] = useState(false)
  const [audit, setAudit] = useState<string | null>('created')
  const active = useRef(false)
  const cleanup = useRef({ onStatusChange, clearLeave })
  useLayoutEffect(() => { cleanup.current = { onStatusChange, clearLeave } }, [onStatusChange, clearLeave])
  useLayoutEffect(() => {
    if (open) onStatusChange({ dirty: draft !== saved, saving: false })
  }, [open, draft, saved, onStatusChange])
  useEffect(() => () => {
    if (active.current) {
      cleanup.current.onStatusChange(clean)
      cleanup.current.clearLeave()
    }
  }, [])

  function show() {
    active.current = true
    onStatusChange(clean)
    setDraft(saved)
    setAttempted(false)
    setTab('general')
    setLineDetails(false)
    setAudit('created')
    setOpen(true)
  }
  function close() {
    active.current = false
    clearLeave()
    onStatusChange(clean)
    setOpen(false)
  }
  const cancel = () => requestLeave(close)
  const error = attempted && draft.trim() === '' ? t('suite.required') : undefined

  return <div className="min-w-0 space-y-3">
    <div className="flex flex-wrap gap-3 text-sm">
      <label className="flex items-center gap-2"><input type="checkbox" checked={canEdit} onChange={event => setCanEdit(event.target.checked)}/>{t('suite.sheetCanEdit')}</label>
      <label className="flex items-center gap-2"><input type="checkbox" checked={canReadDocuments} onChange={event => setCanReadDocuments(event.target.checked)}/>{t('suite.sheetCanReadDocs')}</label>
    </div>
    <p className="break-all text-sm text-muted-foreground" role="status">{t('suite.sheetSavedValue', { value: saved })}</p>
    <Dialog open={open} onOpenChange={next => { if (next) show(); else cancel() }}>
      <DialogTrigger asChild><Button type="button" variant="outline">{t('suite.sheetOpen')}</Button></DialogTrigger>
      <DialogContent placement="sheet">
        <DialogHeader>
          <DialogTitle>{t('suite.sheetTitle')}</DialogTitle>
          <DialogDescription>{t('suite.sheetDescription')}</DialogDescription>
        </DialogHeader>
        <div className="flex flex-wrap items-center gap-2">
          <span className="font-mono text-sm">#9007199254740993</span>
          <StatusBadge tone={canEdit ? 'info' : 'neutral'}>{canEdit ? t('suite.sheetCanEdit') : t('suite.locked')}</StatusBadge>
        </div>
        <DetailTabs value={tab} onValueChange={setTab} className="min-w-0">
          <DetailTabsList aria-label={t('suite.sheetSections')}>
            <DetailTabsTrigger value="general">{t('suite.sheetGeneral')}</DetailTabsTrigger>
            <DetailTabsTrigger value="lines">{t('suite.sheetLines')}</DetailTabsTrigger>
            <DetailTabsTrigger value="documents" disabled={!canReadDocuments}>{t('suite.sheetDocuments')}</DetailTabsTrigger>
            <DetailTabsTrigger value="audit">{t('suite.sheetAudit')}</DetailTabsTrigger>
          </DetailTabsList>
          <DetailTabsContent value="general">
            <form noValidate className="min-w-0 space-y-4" onSubmit={event => {
              event.preventDefault()
              if (!canEdit) return
              setAttempted(true)
              if (!draft.trim()) {
                const input = event.currentTarget.elements.namedItem('subject')
                if (input instanceof HTMLInputElement) input.focus()
                return
              }
              setSaved(draft)
              afterSave(close)
            }}>
              <TextField name="subject" label={t('suite.sheetSubject')} value={draft} maxLength={100}
                readOnly={!canEdit} onChange={event => { if (canEdit) setDraft(event.target.value) }} error={error}/>
              {draft !== saved && <InlineFeedback tone="warning" role="status">{t('forms.unsaved')}</InlineFeedback>}
              <FormActions secondaryLabel={t('common.close')} onSecondary={cancel}
                primary={canEdit ? { label: t('suite.sheetSave'), pending: false } : undefined}/>
            </form>
          </DetailTabsContent>
          <DetailTabsContent value="lines">
            <div className="rounded-lg border p-3">
              <SectionDisclosure title={t('suite.sheetLineDetails')} open={lineDetails} onOpenChange={setLineDetails}>
                <dl className="grid gap-2 text-sm sm:grid-cols-2">
                  <div><dt className="text-muted-foreground">{t('suite.reference')}</dt><dd className="font-mono">DEMO-01</dd></div>
                  <div><dt className="text-muted-foreground">{t('suite.quantity')}</dt><dd>2</dd></div>
                </dl>
              </SectionDisclosure>
            </div>
          </DetailTabsContent>
          {canReadDocuments && <DetailTabsContent value="documents">
            <p className="break-words rounded-lg border p-3 text-sm">DEMO-397.pdf</p>
            <InlineFeedback tone="info" role="status">{t('suite.sheetLocalDocument')}</InlineFeedback>
          </DetailTabsContent>}
          <DetailTabsContent value="audit">
            <div className="divide-y rounded-lg border px-3">
              <SectionDisclosure title={t('suite.sheetCreated')} open={audit === 'created'}
                onOpenChange={next => setAudit(next ? 'created' : null)} className="py-2">
                <p className="pb-2 text-sm text-muted-foreground">{t('suite.sheetCreatedEvent')}</p>
              </SectionDisclosure>
              <SectionDisclosure title={t('suite.sheetChanged')} open={audit === 'changed'}
                onOpenChange={next => setAudit(next ? 'changed' : null)} className="py-2">
                <p className="pb-2 text-sm text-muted-foreground">{t('suite.sheetChangedEvent')}</p>
              </SectionDisclosure>
            </div>
          </DetailTabsContent>
        </DetailTabs>
      </DialogContent>
    </Dialog>
  </div>
}
