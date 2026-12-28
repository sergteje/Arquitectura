import { useRef, useState } from 'react'
import { Button } from '@/components/ui/button'
import { SelectField } from '@/components/ui/fields'
import { AlertDialog, AlertDialogAction, AlertDialogCancel, AlertDialogContent, AlertDialogDescription, AlertDialogFooter, AlertDialogTitle } from '@/components/ui/alert-dialog'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/components/ui/dialog'
import { AttachmentList, type AttachmentItem } from '@/shared/ui/attachmentList'
import { InlineFeedback } from '@/shared/ui/operationalFeedback'
import { t, useUiLocale } from '@/lib/uiText'

const fixture: AttachmentItem = { id: 'demo-1', fileName: 'DEMO-01.pdf', contentType: 'application/pdf', sizeBytes: 21504, transfer: { kind: 'ready' } }
const incoming: AttachmentItem = { id: 'demo-2', fileName: 'DEMO-02.xlsx', contentType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', sizeBytes: 123000, transfer: { kind: 'uploading', progress: 0 } }

export function AttachmentExamples() {
  useUiLocale()
  const [scope, setScope] = useState('A')
  return <>
    <SelectField label={t('suite.attach.scope')} value={scope} onChange={event => setScope(event.target.value)}>
      <option value="A">A</option><option value="B">B</option>
    </SelectField>
    <AttachmentDemo key={scope} scope={scope}/>
  </>
}

/** Deterministic local controls only. Never generate a URL, fetch, upload or
 * open real content; changing the fictitious scope discards the entire state. */
function AttachmentDemo({ scope }: { scope: string }) {
  const [items, setItems] = useState<AttachmentItem[]>(scope === 'A' ? [fixture] : [])
  const [mode, setMode] = useState<'ready' | 'loading' | 'error'>('ready')
  const [canRead, setCanRead] = useState(true)
  const [canDelete, setCanDelete] = useState(true)
  const [readOnly, setReadOnly] = useState(false)
  const [disabled, setDisabled] = useState(false)
  const [preview, setPreview] = useState<AttachmentItem | null>(null)
  const [deleteTarget, setDeleteTarget] = useState<AttachmentItem | null>(null)
  const [last, setLast] = useState('')
  const returnFocus = useRef<HTMLElement | null>(null)
  const fallbackFocus = useRef<HTMLInputElement>(null)
  function restoreFocus(event: Event) {
    event.preventDefault()
    const target = returnFocus.current
    if (target?.isConnected && !target.matches(':disabled')) target.focus()
    else fallbackFocus.current?.focus()
    returnFocus.current = null
  }
  const pending = items.find(item => item.transfer.kind === 'uploading')
  const update = (item: AttachmentItem, transfer: AttachmentItem['transfer']) =>
    setItems(previous => previous.map(current => current.id === item.id ? { ...current, transfer } : current))
  const blocked = disabled || readOnly || !canRead || mode !== 'ready'
  return <div className="min-w-0 space-y-4">
    <p className="text-xs text-muted-foreground">{t('suite.attach.notice')}</p>
    <SelectField label={t('suite.dataState')} value={mode} onChange={event => {
      const value = event.target.value
      if (value === 'ready' || value === 'loading' || value === 'error') setMode(value)
    }}>
      <option value="ready">{t('suite.normal')}</option><option value="loading">{t('suite.loading')}</option><option value="error">{t('suite.error')}</option>
    </SelectField>
    <div className="flex flex-wrap gap-3 text-sm">
      <label className="flex items-center gap-2"><input ref={fallbackFocus} type="checkbox" checked={canRead} onChange={event => { setCanRead(event.target.checked); setPreview(null); setDeleteTarget(null); setLast('') }}/>{t('suite.attach.read')}</label>
      <label className="flex items-center gap-2"><input type="checkbox" checked={canDelete} onChange={event => { setCanDelete(event.target.checked); setDeleteTarget(null) }}/>{t('suite.attach.remove')}</label>
      <label className="flex items-center gap-2"><input type="checkbox" checked={readOnly} onChange={event => { setReadOnly(event.target.checked); setDeleteTarget(null) }}/>{t('suite.locked')}</label>
      <label className="flex items-center gap-2"><input type="checkbox" checked={disabled} onChange={event => { setDisabled(event.target.checked); setDeleteTarget(null); setPreview(null) }}/>{t('suite.disabled')}</label>
    </div>
    {canRead ? <AttachmentList label={t('suite.attachments')} items={items} state={mode} disabled={disabled} readOnly={readOnly}
      actions={()=>({
        onPreview: item => { returnFocus.current = document.activeElement as HTMLElement; setPreview(item) }, onDownload: item => setLast(item.fileName),
        onDelete: canDelete ? item => { returnFocus.current = document.activeElement as HTMLElement; setDeleteTarget(item) } : undefined,
        onCancel: item => update(item, { kind:'cancelled' }),
        onRetry: item => update(item, { kind:'uploading', progress: 0 }),
      })}/> : <InlineFeedback tone="warning" role="status">{t('suite.attach.denied')}</InlineFeedback>}
    <div className="flex flex-wrap gap-2">
      <Button type="button" disabled={blocked || items.some(item => item.id === incoming.id)}
        onClick={()=>setItems(previous=>[...previous,incoming])}>{t('suite.attach.start')}</Button>
      <Button type="button" variant="outline" disabled={blocked || !pending} onClick={()=>{
        if (!pending || pending.transfer.kind !== 'uploading') return
        const progress = (pending.transfer.progress ?? 0) + 25
        update(pending, progress >= 100 ? {kind:'ready'} : {kind:'uploading',progress})
      }}>{t('suite.attach.advance')}</Button>
      <Button type="button" variant="outline" disabled={blocked || !pending} onClick={()=>pending && update(pending,{kind:'error'})}>{t('suite.attach.fail')}</Button>
    </div>
    {canRead && last && <InlineFeedback tone="success" role="status">{t('suite.attach.downloaded',{name:last})}</InlineFeedback>}
    <Dialog open={Boolean(preview) && canRead && !disabled} onOpenChange={open=>!open && setPreview(null)}>
      <DialogContent onCloseAutoFocus={restoreFocus}>
        <DialogTitle>{t('attachment.preview')}</DialogTitle>
        <DialogDescription>{t('suite.attach.previewNotice')}</DialogDescription>
        <p className="break-all text-sm font-medium">{preview?.fileName}</p>
      </DialogContent>
    </Dialog>
    <AlertDialog open={Boolean(deleteTarget) && !blocked && canDelete} onOpenChange={open=>!open && setDeleteTarget(null)}>
      <AlertDialogContent onCloseAutoFocus={restoreFocus}>
        <AlertDialogTitle>{t('attachment.delete')}</AlertDialogTitle>
        <AlertDialogDescription>{t('suite.attach.confirm',{name:deleteTarget?.fileName ?? ''})}</AlertDialogDescription>
        <AlertDialogFooter><AlertDialogCancel>{t('common.cancel')}</AlertDialogCancel><AlertDialogAction onClick={()=>{
          if (deleteTarget && !blocked && canDelete) setItems(previous=>previous.filter(item=>item.id!==deleteTarget.id))
          setDeleteTarget(null)
        }}>{t('attachment.delete')}</AlertDialogAction></AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  </div>
}
