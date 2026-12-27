import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { parsePositiveBigintText } from '@/services/organizationsApi'
import { useOrganizationScope } from '@/components/organizations/organizationScope'
import { t, useUiLocale } from '@/lib/uiText'
import type { FormStatus } from '@/components/common'
import { canManageCustomFields, canWriteRequests } from '@/services/labRequestsApi'
import { LabRequestsGrid } from './LabRequestsGrid'
import { LabRequestEditor } from './LabRequestEditor'
import { CustomSchemaEditor } from './CustomSchemaEditor'

type LocalEditor = 'new' | 'schema'
interface Props {
  requestId: string | null
  onOpenRequest: (id: string) => void
  onCloseRequest: (saved: boolean) => void
  onStatusChange: (status: FormStatus) => void
  requestLeave: (action: () => void) => void
  clearLeave: () => void
}
const clean: FormStatus = { dirty: false, saving: false }

function addRecord(documents: string[], id: string | null) {
  return id && !documents.includes(id) ? [...documents.slice(-7), id] : documents
}

/** Existing-record editors are route-backed; new/schema editors remain local. */
export function LabRequestsWorkspace({ requestId, onOpenRequest, onCloseRequest, onStatusChange, requestLeave, clearLeave }: Props) {
  useUiLocale()
  const scope = useOrganizationScope()
  const canRead = scope.permissions.includes('requests.read') || scope.permissions.includes('requests.read.own')
  const activeRequest = canRead ? parsePositiveBigintText(requestId) : null
  const [view, setView] = useState(() => ({
    requestId: activeRequest, local: null as LocalEditor | null, documents: activeRequest ? [activeRequest] : [],
  }))
  // A committed URL change discards the old editor only after the router has
  // completed its dirty/saving check. Browser Back/Forward use the same path.
  if (view.requestId !== activeRequest) {
    setView({ requestId: activeRequest, local: null, documents: addRecord(view.documents, activeRequest) })
  }
  const local = view.requestId === activeRequest ? view.local : null
  const editorOpen = activeRequest !== null || local !== null
  const activeEditor = useRef(false)
  const cleanup = useRef({ onStatusChange, clearLeave })
  useEffect(() => { cleanup.current = { onStatusChange, clearLeave } }, [onStatusChange, clearLeave])
  useLayoutEffect(() => { activeEditor.current = editorOpen }, [editorOpen])
  useLayoutEffect(() => { onStatusChange(clean) }, [activeRequest, onStatusChange])
  useEffect(() => () => {
    if (activeEditor.current) { cleanup.current.onStatusChange(clean); cleanup.current.clearLeave() }
  }, [])

  function openLocal(next: LocalEditor) {
    if (!scope.isCurrent() || activeRequest !== null) return
    onStatusChange(clean)
    setView(previous => ({ ...previous, local: next }))
  }
  function openRecord(id: string) {
    if (canRead && scope.isCurrent() && parsePositiveBigintText(id) && activeRequest !== id) onOpenRequest(id)
  }
  function closeLocal() {
    activeEditor.current = false
    clearLeave()
    onStatusChange(clean)
    setView(previous => ({ ...previous, local: null }))
  }
  function cancel() {
    if (activeRequest !== null) onCloseRequest(false) // router blocker only
    else requestLeave(closeLocal)
  }
  function success() {
    if (activeRequest !== null) onCloseRequest(true)
    else closeLocal()
  }
  function recordTabs(inDialog = false) {
    return view.documents.length > 0 && <nav aria-label={t('workspace.recordTabs')} className="flex flex-wrap gap-2">
      {view.documents.map(id => <span key={id} className="flex items-center rounded border">
        <button type="button" className="px-2 py-1 text-sm" aria-current={activeRequest === id ? 'page' : undefined}
          onClick={() => openRecord(id)}>{t('workspace.recordTab', { id })}</button>
        {!inDialog && <button type="button" className="px-2" aria-label={t('workspace.closeRecord', { id })}
          onClick={() => requestLeave(() => setView(previous => ({ ...previous, documents: previous.documents.filter(value => value !== id) })))}>×</button>}
      </span>)}
    </nav>
  }
  const isSchema = local === 'schema'
  return <div className="space-y-3">
    <div className="flex gap-2 flex-wrap">
      {canWriteRequests(scope.permissions) && <Button type="button" onClick={() => openLocal('new')}>{t('labRequests.new')}</Button>}
      {canManageCustomFields(scope.permissions) && <Button type="button" variant="outline" onClick={() => openLocal('schema')}>{t('customFields.manage')}</Button>}
    </div>
    {recordTabs()}
    {canRead && <LabRequestsGrid onRowActivate={openRecord}/>}
    {editorOpen && <Dialog open onOpenChange={opened => { if (!opened) cancel() }}>
      <DialogContent className="max-w-3xl max-h-[85vh] overflow-y-auto">
        <DialogHeader>
          <DialogTitle>{t(isSchema ? 'customFields.manage' : activeRequest === null ? 'labRequests.new' : 'labRequests.detail')}</DialogTitle>
          <DialogDescription>{t(isSchema ? 'customFields.description' : 'labRequests.detailDescription')}</DialogDescription>
        </DialogHeader>
        {recordTabs(true)}
        {isSchema
          ? <CustomSchemaEditor onCancel={cancel} onSuccess={success} onStatusChange={onStatusChange} requestLeave={requestLeave}/>
          : <LabRequestEditor key={activeRequest ?? 'new'} id={activeRequest} onCancel={cancel} onSuccess={success} onStatusChange={onStatusChange}/>}
      </DialogContent>
    </Dialog>}
  </div>
}
