import { useEffect, useId, useRef, useState } from 'react'
import { useQueryClient, type QueryClient } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/common'
import { useTheme } from '@/lib/theme'
import { t, useUiLocale, type UiTextKey } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import { formatDateTimeValue } from '@/components/data-grid/utils/format'
import { organizationQueryFilters, useOrganizationScope, type OrganizationScope } from '@/components/organizations/organizationScope'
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

const importSteps = ['import.step.file', 'import.step.preview', 'import.step.commit', 'import.step.receipt'] as const satisfies readonly UiTextKey[]
const actionClass = 'h-auto min-h-11 w-full whitespace-normal text-center sm:min-h-9 sm:w-auto'
const notice = {
  info: 'rounded-lg bg-info-muted p-3 text-sm text-info break-words',
  warning: 'rounded-lg bg-warning-muted p-3 text-sm text-warning break-words',
  error: 'rounded-lg bg-destructive-muted p-3 text-sm text-destructive break-words',
  success: 'rounded-lg bg-success-muted p-4 text-sm text-success break-words',
} as const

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
  void client.invalidateQueries(organizationQueryFilters(scope, ['lab-requests']))
  void client.invalidateQueries(organizationQueryFilters(scope, ['grids', 'LabRequests']))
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

  // Presentation only: an existing state (or the open confirmation) selects a step.
  const step = state.kind === 'committed' ? 3
    : confirmation !== null || state.kind === 'committing' || state.kind === 'commitFailed' ? 2
      : review || state.kind === 'uploading' || state.kind === 'previewing' || state.kind === 'previewFailed' ? 1 : 0

  return <section aria-labelledby={titleId} className="min-w-0 space-y-4 rounded-xl border bg-card p-4 text-card-foreground sm:p-5">
    <header className="space-y-1">
      <h3 id={titleId} className="text-xl font-semibold tracking-tight">{t('import.title')}</h3>
      <p className="text-sm text-muted-foreground">{t('import.description')}</p>
    </header>
    <ol aria-label={t('import.steps')} className="grid min-w-0 grid-cols-2 gap-2 sm:grid-cols-4">
      {importSteps.map((label, index) => <li key={label} aria-current={index === step ? 'step' : undefined}
        className={`flex min-w-0 items-center gap-2 rounded-lg border p-2 text-sm ${index === step
          ? 'border-primary bg-secondary font-semibold text-secondary-foreground' : 'bg-background text-muted-foreground'}`}>
        <span aria-hidden className={`flex size-7 shrink-0 items-center justify-center rounded-full text-xs font-semibold tabular-nums ${index === step
          ? 'bg-primary text-primary-foreground' : 'bg-muted text-muted-foreground'}`}>{index + 1}</span>
        <span className="min-w-0 break-words">{t(label)}</span>
      </li>)}
    </ol>
    <input ref={inputRef} type="file" hidden aria-label={t('import.chooseFile')} accept=".csv,.xlsx"
      onChange={event => {
        choose(event.target.files?.[0])
        event.target.value = ''
      }} />
    {canChoose && <div className="min-w-0 space-y-3 rounded-lg border border-dashed border-input bg-background p-3">
      {file && <p className="rounded-md bg-muted p-2 text-sm break-all tabular-nums">{t('import.fileSelected', { name: file.name, size: file.size })}</p>}
      <div className="flex min-w-0 flex-col gap-2 sm:flex-row sm:flex-wrap">
        <Button type="button" variant="outline" className={actionClass} onClick={() => inputRef.current?.click()}>{t('import.chooseFile')}</Button>
        <Button type="button" className={actionClass} disabled={!file} onClick={() => void upload()}>{t('import.previewAction')}</Button>
      </div>
    </div>}
    {fileError && <p role="alert" className={notice.error}>{t(fileError)}</p>}
    {state.kind === 'idle' && state.cancelled && <p role="status" className={notice.info}>{t('import.cancelled')}</p>}
    {state.kind === 'uploading' && <p role="status" className={notice.info}>{t('import.uploading')}</p>}
    {state.kind === 'previewing' && <p role="status" className={notice.info}>{t('import.previewing')}</p>}
    {isCancelable && <Button type="button" variant="outline" className={actionClass} onClick={cancel}>{t('import.cancel')}</Button>}
    {state.kind === 'uploadFailed' && <p role="alert" className={notice.error}>{failureText(state.failure, 'import.uploadFailed', 'import.uploadUnconfirmed')}</p>}
    {state.kind === 'previewFailed' && <div className="space-y-3">
      <p role="alert" className={notice.error}>{failureText(state.failure, 'import.previewFailed', 'import.previewFailed')}</p>
      <div className="flex min-w-0 flex-col gap-2 sm:flex-row sm:flex-wrap">
        {canRetry(state.failure) && <Button type="button" variant="outline" className={actionClass} onClick={() => void recheck(state.source)}>
          {t('import.recheckPreview')}
        </Button>}
        <Button type="button" variant="outline" className={actionClass} onClick={reset}>{t('import.newFile')}</Button>
      </div>
    </div>}

    {review && <div className="min-w-0 space-y-4 rounded-xl border bg-background p-3 sm:p-4">
      <header className="min-w-0 space-y-1">
        <h4 className="font-semibold">{t('import.reviewTitle')}</h4>
        <p className="text-sm break-all">{t('import.fileName', { name: review.source.fileName })}</p>
        <p className="text-sm text-muted-foreground tabular-nums">{t('import.expires', { date: formatDateTimeValue(review.preview.expiresAt) })}</p>
      </header>
      <details className="rounded-lg border bg-card p-3 text-xs">
        <summary className="min-h-11 cursor-pointer rounded-sm py-2 font-medium focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background sm:min-h-6 sm:py-1">{t('import.checksum')}</summary>
        <code className="mt-2 block break-all text-muted-foreground">{review.preview.sha256Hex}</code>
      </details>
      <ul className="grid min-w-0 gap-2 text-sm font-medium tabular-nums sm:grid-cols-3">
        <li className="rounded-lg bg-muted p-3">{t('import.rows', { count: review.preview.rows.length })}</li>
        <li className="rounded-lg bg-destructive-muted p-3 text-destructive">{t('import.errorRows', { count: review.preview.rows.filter(row => row.issues.some(issue => issue.severity === 'error')).length })}</li>
        <li className="rounded-lg bg-warning-muted p-3 text-warning">{t('import.warningRows', { count: review.preview.rows.filter(row => row.issues.some(issue => issue.severity === 'warning')).length })}</li>
      </ul>
      <ImportPreviewTable preview={review.preview} />
      {state.kind === 'review' && <>
        {!review.preview.canCommit && <p role="status" className={notice.warning}>{t('import.commitBlocked')}</p>}
        <div className="flex min-w-0 flex-col gap-2 sm:flex-row sm:flex-wrap">
          <Button type="button" className={actionClass} disabled={!review.preview.canCommit} onClick={() => setConfirmation(review)}>{t('import.commitAction')}</Button>
          <Button type="button" variant="outline" className={actionClass} onClick={() => void recheck(review.source)}>{t('import.recheckPreview')}</Button>
          <Button type="button" variant="outline" className={actionClass} onClick={reset}>{t('import.newFile')}</Button>
        </div>
      </>}
      {state.kind === 'committing' && <p role="status" className={notice.info}>{t('import.committing')}</p>}
      {state.kind === 'commitFailed' && <div className="space-y-3">
        <p role="alert" className={notice.error}>{failureText(state.failure, 'import.commitFailed', 'import.commitUnconfirmed')}</p>
        <div className="flex min-w-0 flex-col gap-2 sm:flex-row sm:flex-wrap">
          {canRetry(state.failure) && <Button type="button" className={actionClass} onClick={() => setConfirmation(review)}>{t('import.retryCommit')}</Button>}
          {state.failure?.status !== 404 && <Button type="button" variant="outline" className={actionClass} onClick={() => void recheck(review.source)}>{t('import.recheckPreview')}</Button>}
          {/* A failed/uncertain commit cannot trigger a new upload accidentally. */}
          {state.failure?.status === 404 && <Button type="button" variant="outline" className={actionClass} onClick={reset}>{t('import.newFile')}</Button>}
        </div>
      </div>}
    </div>}
    {state.kind === 'committed' && <div className="space-y-3">
      <div role="status" className={notice.success}>
        <h4 className="font-semibold">{t('import.receiptTitle')}</h4>
        <p className="mt-1 text-lg font-semibold tabular-nums">{t('import.receiptCount', { count: state.receipt.requestCount })}</p>
        <p className="mt-1 tabular-nums">{t('import.committedAt', { date: formatDateTimeValue(state.receipt.committedAt) })}</p>
      </div>
      <Button type="button" variant="outline" className={actionClass} onClick={reset}>{t('import.newFile')}</Button>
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
