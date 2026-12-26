import { useEffect, useId, useRef, useState } from 'react'
import { useQueryClient, type QueryClient } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/common'
import { useTheme } from '@/lib/theme'
import { t, useUiLocale, type UiTextKey } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import { formatDateTimeValue } from '@/components/data-grid/utils/format'
import { organizationQueryKey, useOrganizationScope, type OrganizationScope } from '@/components/organizations/organizationScope'
import { type OrganizationFailure } from '@/services/organizationsApi'
import {
  canImportRequests, importContentType, MAX_IMPORT_BYTES, requestImportsApi,
  type ImportDocument, type ImportPreview, type ImportReceipt,
} from '@/services/requestImportsApi'
import { ImportPreviewTable } from './ImportPreviewTable'

type Failure = OrganizationFailure['error'] | null // null = transport outcome not confirmed
type Review = { source: ImportDocument; preview: ImportPreview }
type State =
  | { kind: 'idle'; cancelled?: boolean }
  | { kind: 'uploading' }
  | { kind: 'previewing'; source: ImportDocument }
  | ({ kind: 'review' | 'committing' } & Review)
  | { kind: 'uploadFailed'; failure: Failure }
  | { kind: 'previewFailed'; source: ImportDocument; failure: Failure }
  | ({ kind: 'commitFailed'; failure: Failure } & Review)
  | { kind: 'committed'; receipt: ImportReceipt }

function failureText(failure: Failure, fallback: UiTextKey, uncertain: UiTextKey) {
  if (!failure) return t(uncertain)
  if (failure.kind === 'invalidResponse') return t('import.invalidResponse')
  if (failure.status === 404) return t('import.sourceUnavailable')
  return problemMessage({ status: failure.status, code: failure.code }, t(fallback))
}

function canRetry(failure: Failure) {
  return !failure || failure.kind === 'invalidResponse'
    || failure.status === 429 || (failure.status !== undefined && failure.status >= 500)
}

function invalidateRequests(client: QueryClient, scope: OrganizationScope) {
  // All language-specific variants for the current lease, never the global Weather client.
  const prefix = organizationQueryKey(scope, []).slice(0, -1)
  void client.invalidateQueries({
    queryKey: prefix,
    predicate: query => query.queryKey[prefix.length + 1] === 'lab-requests'
      || (query.queryKey[prefix.length + 1] === 'grids' && query.queryKey[prefix.length + 2] === 'LabRequests'),
  })
}

function AuthorizedImport({ scope }: { scope: OrganizationScope }) {
  useUiLocale()
  const client = useQueryClient()
  const { resolvedTheme } = useTheme()
  const titleId = useId()
  const inputRef = useRef<HTMLInputElement>(null)
  const operation = useRef<AbortController | null>(null)
  const [file, setFile] = useState<File | null>(null)
  const [fileError, setFileError] = useState<UiTextKey | null>(null)
  const [state, setState] = useState<State>({ kind: 'idle' })
  const [confirmation, setConfirmation] = useState<Review | null>(null)

  useEffect(() => () => { operation.current?.abort(); operation.current = null }, [])

  const busy = state.kind === 'uploading' || state.kind === 'previewing' || state.kind === 'committing'
  const isCancelable = state.kind === 'uploading' || state.kind === 'previewing'

  function start() {
    if (operation.current || !scope.isCurrent() || !canImportRequests(scope.permissions)) return null
    const controller = new AbortController()
    operation.current = controller
    return controller
  }
  function current(controller: AbortController) {
    return operation.current === controller && !controller.signal.aborted && scope.isCurrent()
  }
  function finish(controller: AbortController) {
    if (operation.current === controller) operation.current = null
  }

  function choose(candidate: File | undefined) {
    if (busy) return
    setState({ kind: 'idle' })
    setFile(null)
    setFileError(null)
    if (!candidate) return
    if (!importContentType(candidate.name)) { setFileError('import.invalidFile'); return }
    if (!candidate.size) { setFileError('import.emptyFile'); return }
    if (candidate.size > MAX_IMPORT_BYTES) { setFileError('import.tooLarge'); return }
    setFile(candidate)
  }

  function cancel() {
    if (!isCancelable) return
    operation.current?.abort()
    operation.current = null
    setFile(null)
    setState({ kind: 'idle', cancelled: true })
  }

  function complete(receipt: ImportReceipt) {
    setState({ kind: 'committed', receipt })
    invalidateRequests(client, scope)
  }

  async function previewInside(source: ImportDocument, controller: AbortController) {
    setState({ kind: 'previewing', source })
    try {
      const result = await requestImportsApi.preview(scope, source.id, controller.signal)
      if (!current(controller)) return
      finish(controller)
      if (!result.ok) { setState({ kind: 'previewFailed', source, failure: result.error }); return }
      const preview = result.value
      if (preview.committedAt !== null && preview.committedCount !== null) {
        complete({ previewId: preview.previewId, requestCount: preview.committedCount, committedAt: preview.committedAt })
      } else setState({ kind: 'review', source, preview })
    } catch {
      if (current(controller)) { finish(controller); setState({ kind: 'previewFailed', source, failure: null }) }
    }
  }

  async function upload() {
    if (!file) return
    const controller = start()
    if (!controller) return
    const selected = file
    setFile(null)
    setState({ kind: 'uploading' })
    try {
      const result = await requestImportsApi.upload(scope, selected, controller.signal)
      if (!current(controller)) return
      if (!result.ok) { finish(controller); setState({ kind: 'uploadFailed', failure: result.error }); return }
      await previewInside(result.value, controller)
    } catch {
      if (current(controller)) { finish(controller); setState({ kind: 'uploadFailed', failure: null }) }
    } finally { finish(controller) }
  }

  async function recheck(source: ImportDocument) {
    const controller = start()
    if (!controller) return
    try { await previewInside(source, controller) } finally { finish(controller) }
  }

  async function commit(review: Review) {
    setConfirmation(null)
    if (!review.preview.canCommit || review.preview.committedAt !== null) return
    const controller = start()
    if (!controller) return
    const snapshot: Review = { source: review.source, preview: review.preview }
    setState({ kind: 'committing', ...snapshot })
    try {
      const result = await requestImportsApi.commit(scope, review.preview.previewId, controller.signal)
      if (!current(controller)) return
      finish(controller)
      if (!result.ok) { setState({ kind: 'commitFailed', ...snapshot, failure: result.error }); return }
      complete(result.value)
    } catch {
      if (current(controller)) { finish(controller); setState({ kind: 'commitFailed', ...snapshot, failure: null }) }
    } finally { finish(controller) }
  }

  function reset() {
    if (busy) return
    setFile(null)
    setFileError(null)
    setState({ kind: 'idle' })
  }

  const review = state.kind === 'review' || state.kind === 'commitFailed' || state.kind === 'committing' ? state : null
  const canChoose = state.kind === 'idle' || state.kind === 'uploadFailed'

  return <section aria-labelledby={titleId} className="space-y-4 rounded-lg border p-4">
    <h3 id={titleId} className="font-semibold">{t('import.title')}</h3>
    <p className="text-sm text-muted-foreground">{t('import.description')}</p>
    <input ref={inputRef} type="file" hidden aria-label={t('import.chooseFile')} accept=".csv,.xlsx"
      onChange={event => {
        choose(event.target.files?.[0])
        event.target.value = ''
      }} />
    {canChoose && <div className="flex flex-wrap gap-2">
      <Button type="button" variant="outline" onClick={() => inputRef.current?.click()}>{t('import.chooseFile')}</Button>
      <Button type="button" disabled={!file} onClick={() => void upload()}>{t('import.previewAction')}</Button>
    </div>}
    {file && <p className="text-sm break-all">{t('import.fileSelected', { name: file.name, size: file.size })}</p>}
    {fileError && <p role="alert" className="text-destructive">{t(fileError)}</p>}
    {state.kind === 'idle' && state.cancelled && <p role="status">{t('import.cancelled')}</p>}
    {state.kind === 'uploading' && <p role="status">{t('import.uploading')}</p>}
    {state.kind === 'previewing' && <p role="status">{t('import.previewing')}</p>}
    {isCancelable && <Button type="button" variant="outline" onClick={cancel}>{t('import.cancel')}</Button>}
    {state.kind === 'uploadFailed' && <p role="alert">{failureText(state.failure, 'import.uploadFailed', 'import.uploadUnconfirmed')}</p>}
    {state.kind === 'previewFailed' && <div className="space-y-2">
      <p role="alert">{failureText(state.failure, 'import.previewFailed', 'import.previewFailed')}</p>
      {canRetry(state.failure) && <Button type="button" variant="outline" onClick={() => void recheck(state.source)}>
        {t('import.recheckPreview')}
      </Button>}
      <Button type="button" variant="outline" onClick={reset}>{t('import.newFile')}</Button>
    </div>}

    {review && <div className="space-y-3">
      <h4 className="font-semibold">{t('import.reviewTitle')}</h4>
      <p className="text-sm break-all">{t('import.fileName', { name: review.source.fileName })}</p>
      <p className="text-sm">{t('import.expires', { date: formatDateTimeValue(review.preview.expiresAt) })}</p>
      <details className="text-xs"><summary>{t('import.checksum')}</summary><code className="break-all">{review.preview.sha256Hex}</code></details>
      <div className="flex flex-wrap gap-4 text-sm">
        <span>{t('import.rows', { count: review.preview.rows.length })}</span>
        <span>{t('import.errorRows', { count: review.preview.rows.filter(row => row.issues.some(issue => issue.severity === 'error')).length })}</span>
        <span>{t('import.warningRows', { count: review.preview.rows.filter(row => row.issues.some(issue => issue.severity === 'warning')).length })}</span>
      </div>
      <ImportPreviewTable preview={review.preview} />
      {state.kind === 'review' && <>
        {!review.preview.canCommit && <p role="status">{t('import.commitBlocked')}</p>}
        <div className="flex flex-wrap gap-2">
          <Button type="button" disabled={!review.preview.canCommit} onClick={() => setConfirmation(review)}>{t('import.commitAction')}</Button>
          <Button type="button" variant="outline" onClick={() => void recheck(review.source)}>{t('import.recheckPreview')}</Button>
          <Button type="button" variant="outline" onClick={reset}>{t('import.newFile')}</Button>
        </div>
      </>}
      {state.kind === 'committing' && <p role="status">{t('import.committing')}</p>}
      {state.kind === 'commitFailed' && <div className="space-y-2">
        <p role="alert">{failureText(state.failure, 'import.commitFailed', 'import.commitUnconfirmed')}</p>
        <div className="flex flex-wrap gap-2">
          {canRetry(state.failure) && <Button type="button" onClick={() => setConfirmation(review)}>{t('import.retryCommit')}</Button>}
          {state.failure?.status !== 404 && <Button type="button" variant="outline" onClick={() => void recheck(review.source)}>{t('import.recheckPreview')}</Button>}
          {/* A failed/uncertain commit cannot trigger a new upload accidentally. */}
          {state.failure?.status === 404 && <Button type="button" variant="outline" onClick={reset}>{t('import.newFile')}</Button>}
        </div>
      </div>}
    </div>}
    {state.kind === 'committed' && <div className="space-y-2">
      <div role="status">
      <h4 className="font-medium">{t('import.receiptTitle')}</h4>
      <p>{t('import.receiptCount', { count: state.receipt.requestCount })}</p>
      <p>{t('import.committedAt', { date: formatDateTimeValue(state.receipt.committedAt) })}</p>
      </div>
      <Button type="button" variant="outline" onClick={reset}>{t('import.newFile')}</Button>
    </div>}

    <ConfirmDialog isOpen={confirmation !== null} isDark={resolvedTheme === 'dark'} isPending={false}
      title={t('import.confirmTitle')} description={t('import.confirmDescription', { count: confirmation?.preview.rows.length ?? 0 })}
      confirmLabel={t('import.commitAction')} variant="default" closeOnConfirm={false}
      onOpenChange={open => { if (!open) setConfirmation(null) }}
      onConfirm={() => { if (confirmation) void commit(confirmation) }} />
  </section>
}

/** Only verified organization context mounts the workflow. No UI grants server permission. */
export function ImportRequestsPanel() {
  const scope = useOrganizationScope()
  if (!canImportRequests(scope.permissions)) return null
  return <AuthorizedImport scope={scope} />
}
