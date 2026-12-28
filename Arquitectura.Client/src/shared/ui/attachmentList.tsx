import { Download, Eye, FileText, RotateCcw, Trash2, X } from 'lucide-react'
import type { ReactNode } from 'react'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { t, useUiLocale, type UiTextKey } from '@/lib/uiText'
import { InlineFeedback, StatusBadge, type StatusTone } from './operationalFeedback'

type TransferState = { kind: 'ready' | 'cancelled' | 'error' } | { kind: 'uploading'; progress?: number }

export interface AttachmentItem {
  id: string
  fileName: string
  contentType: string
  sizeBytes: number
  transfer: TransferState
}

interface AttachmentActions<T extends AttachmentItem> {
  /** Supply only actions the current scope/item grants; the server must check again. */
  onPreview?: (item: T) => void
  onDownload?: (item: T) => void
  onDelete?: (item: T) => void
  onCancel?: (item: T) => void
  onRetry?: (item: T) => void
}
const states: Record<TransferState['kind'], { label: UiTextKey; tone: StatusTone }> = {
  ready: { label: 'attachment.ready', tone: 'success' },
  uploading: { label: 'attachment.uploading', tone: 'info' },
  cancelled: { label: 'attachment.cancelled', tone: 'neutral' },
  error: { label: 'attachment.failed', tone: 'destructive' },
}
const types: Readonly<Record<string, string>> = {
  'application/pdf': 'PDF',
  'text/csv': 'CSV',
  'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet': 'XLSX',
}

function fileSize(bytes: number, locale: string) {
  const size = Number.isSafeInteger(bytes) && bytes >= 0 ? bytes : null
  if (size === null) return t('attachment.unknownSize')
  const format = new Intl.NumberFormat(locale, { maximumFractionDigits: 1 })
  if (size >= 1024 * 1024) return format.format(size / (1024 * 1024)) + ' MiB'
  if (size >= 1024) return format.format(size / 1024) + ' KiB'
  return format.format(size) + ' B'
}

/** Presentation only: IDs/metadata from the caller, no URLs, file reads, API or
 * cached private data. Feature owns scoped cancellation and delete confirmation. */
export function AttachmentList<T extends AttachmentItem>({ items, label, actions, disabled = false, readOnly = false,
  state = 'ready', renderDetails }: {
  items: readonly T[]
  label: string
  actions: (item: T) => AttachmentActions<T>
  disabled?: boolean
  readOnly?: boolean
  state?: 'ready' | 'loading' | 'error'
  renderDetails?: (item: T) => ReactNode
}) {
  const locale = useUiLocale()
  if (state === 'loading') return <div role="status" aria-busy="true" className="space-y-2">
    <p className="text-sm text-muted-foreground">{t('attachment.loading')}</p>
    <Skeleton className="h-16 w-full" aria-hidden="true"/>
  </div>
  if (state === 'error') return <InlineFeedback tone="destructive" role="alert">{t('attachment.listFailed')}</InlineFeedback>
  if (!items.length) return <InlineFeedback tone="neutral" role="status">{t('attachment.empty')}</InlineFeedback>
  return <ul aria-label={label} className="min-w-0 space-y-2">
    {items.map(item => {
      const transfer = item.transfer
      const { label: stateLabel, tone } = states[transfer.kind]
      const allowed = actions(item)
      const ready = transfer.kind === 'ready'
      const progress = transfer.kind === 'uploading' && typeof transfer.progress === 'number' && Number.isFinite(transfer.progress)
        ? Math.max(0, Math.min(100, transfer.progress)) : undefined
      return <li key={item.id} className="min-w-0 space-y-3 rounded-lg border bg-card p-3">
        <div className="flex min-w-0 items-start gap-3">
          <div className="rounded-md bg-muted p-2 text-muted-foreground"><FileText aria-hidden="true" className="size-5"/></div>
          <div className="min-w-0 flex-1">
            <p className="break-all text-sm font-medium">{item.fileName}</p>
            <p className="break-words text-xs text-muted-foreground">{types[item.contentType] ?? t('attachment.unknownType')} · {fileSize(item.sizeBytes, locale)}</p>
            {renderDetails?.(item)}
          </div>
          <StatusBadge tone={tone}>{t(stateLabel)}</StatusBadge>
        </div>
        {transfer.kind === 'uploading' && <div className="space-y-1">
          <progress aria-label={t('attachment.progress', { name: item.fileName })} max={100} value={progress}
            className="block h-2 w-full accent-primary"/>
          <p className="text-xs tabular-nums text-muted-foreground">{progress === undefined ? t('attachment.uploading') : new Intl.NumberFormat(locale, {style:'percent',maximumFractionDigits:0}).format(progress/100)}</p>
        </div>}
        {transfer.kind === 'error' && <InlineFeedback tone="destructive" role="alert">{t('attachment.transferFailed')}</InlineFeedback>}
        <div className="flex min-w-0 flex-wrap gap-2">
          {ready && allowed.onPreview && <Button type="button" variant="outline" size="sm" className="min-h-11 sm:min-h-9" disabled={disabled}
            aria-label={t('attachment.previewName', { name: item.fileName })} onClick={() => allowed.onPreview?.(item)}><Eye aria-hidden="true"/>{t('attachment.preview')}</Button>}
          {ready && allowed.onDownload && <Button type="button" variant="outline" size="sm" className="min-h-11 sm:min-h-9" disabled={disabled}
            aria-label={t('attachment.downloadName', { name: item.fileName })} onClick={() => allowed.onDownload?.(item)}><Download aria-hidden="true"/>{t('attachment.download')}</Button>}
          {ready && !readOnly && allowed.onDelete && <Button type="button" variant="outline" size="sm" className="min-h-11 sm:min-h-9" disabled={disabled}
            aria-label={t('attachment.deleteName', { name: item.fileName })} onClick={() => allowed.onDelete?.(item)}><Trash2 aria-hidden="true"/>{t('attachment.delete')}</Button>}
          {transfer.kind === 'uploading' && allowed.onCancel && <Button type="button" variant="outline" size="sm" className="min-h-11 sm:min-h-9" disabled={disabled}
            aria-label={t('attachment.cancelName', { name: item.fileName })} onClick={() => allowed.onCancel?.(item)}><X aria-hidden="true"/>{t('common.cancel')}</Button>}
          {(transfer.kind === 'error' || transfer.kind === 'cancelled') && !readOnly && allowed.onRetry && <Button type="button" variant="outline" size="sm" className="min-h-11 sm:min-h-9" disabled={disabled}
            aria-label={t('attachment.retryName', { name: item.fileName })} onClick={() => allowed.onRetry?.(item)}><RotateCcw aria-hidden="true"/>{t('common.retry')}</Button>}
        </div>
      </li>
    })}
  </ul>
}
