import { localizedError, technicalErrorDetail } from '@/lib/problem'
import { useUiLocale, t, type UiTextKey } from '@/lib/uiText'
import { useId, useState } from 'react'
import { Download } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { cn } from '@/lib/utils'
import type { DataTableRestAdapter } from '../../adapters/rest/dataTableRestAdapter'
import { useDataGridContext } from '../../core/DataGridContext'
import { gridPopupClass, useGridPopup } from '../toolbar/useGridPopup'
import { useCreateGridExport, useGridExportStatus, useGridAdapter } from '../../hooks'
import type { GridExportRequest } from '../../types/grid'
import { buildSelectedExport } from './selectedExport'

const menuItemClass =
  'block min-h-8 w-full rounded-md px-2 py-1.5 text-left text-sm hover:bg-accent hover:text-accent-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:opacity-50'

export interface DataGridExportMenuProps {
  adapter?: DataTableRestAdapter
  className?: string
  label?: string
}

export function DataGridExportMenu({
  adapter: providedAdapter,
  className,
  label = t('grid.export'),
}: DataGridExportMenuProps) {
  useUiLocale()
  const grid = useDataGridContext()
  const adapter = useGridAdapter({ adapter: providedAdapter ?? grid.adapter })
  const tableKey = grid.tableKey ?? grid.definition?.tableKey ?? ''
  const { groupBy, groupPath: _groupPath, ...exportQuery } = grid.queryRequest
  const grouped = Boolean(groupBy?.length)
  const createExport = useCreateGridExport(tableKey, { adapter })
  const { open, setOpen, id, containerRef, triggerRef, panelRef, onKeyDown, onBlur } = useGridPopup(grid.selectedRowCount > 0 ? 'start' : 'end')
  const [requestId, setRequestId] = useState('')
  const [requestedFormat, setRequestedFormat] = useState<'csv' | 'xlsx'>('csv')
  const [createError, setCreateError] = useState<{ error: unknown; key: UiTextKey } | null>(null)
  const [downloading, setDownloading] = useState(false)
  const statusQuery = useGridExportStatus(tableKey, requestId, { adapter })
  const selectionReasonId = useId()
  const hasSelection = grid.selectedRowCount > 0
  const selectedExport = buildSelectedExport({
    query: grid.queryRequest,
    rowIds: grid.selectedRowIds,
    allMatching: grid.allMatchingSelected,
    identityKey: grid.selectedExportKey,
    identityKind: grid.selectedExportIdentity,
    remote: grid.isRemoteData,
    ready: !grid.isFetching && !grid.error && grid.query.search.trim() === (grid.queryRequest.search ?? ''),
  })

  if (!grid.definition?.capabilities.export) {
    return null
  }

  const startExport = (request: GridExportRequest | null, format: 'csv' | 'xlsx') => {
    if (!request || createExport.isPending) return
    setCreateError(null)
    createExport.mutate(
      { ...request, format },
      {
        onSuccess: (response) => {
          setRequestedFormat(format)
          setRequestId(response.requestId)
          setOpen(false)
        },
        onError: (error) => {
          setCreateError({ error, key: 'api.createExport' })
        },
      },
    )
  }

  const startRegularExport = (allFiltered: boolean, format: 'csv' | 'xlsx') => {
    if (grouped && !allFiltered) return
    startExport({ ...exportQuery, allFiltered }, format)
  }

  const downloadFile = () => {
    if (!requestId) return
    setCreateError(null)
    setDownloading(true)
    void adapter
      .downloadExport(requestId)
      .then((blob) => {
        if (adapter.organizationScope && !adapter.organizationScope.isCurrent()) return
        const url = URL.createObjectURL(blob)
        const anchor = document.createElement('a')
        anchor.href = url
        anchor.download = statusQuery.data?.fileName ?? `export.${requestedFormat}`
        document.body.appendChild(anchor)
        anchor.click()
        anchor.remove()
        URL.revokeObjectURL(url)
      })
      .catch((error: unknown) => {
        setCreateError({ error, key: 'grid.downloadFailed' })
      })
      .finally(() => setDownloading(false))
  }

  const technicalDetail = adapter.organizationScope ? null : technicalErrorDetail(createError?.error ?? statusQuery.error)
  const status = statusQuery.data
  const isExcel = status?.fileName ? status.fileName.toLowerCase().endsWith('.xlsx') : requestedFormat === 'xlsx'
  const statusMessage = createError
    ? localizedError(createError.error, t(createError.key))
    : statusQuery.isError
      ? t('grid.exportStatusError', { detail: localizedError(statusQuery.error, t('common.error')) })
      : status
      ? status.status === 'Completed'
        ? t('grid.exportReady', { suffix: status.fileName ? `: ${status.fileName}` : '' })
        : status.status === 'Failed'
          ? t('grid.exportFailed')
          : t('grid.exportProgress')
      : requestId
        ? t('grid.exportQueued')
        : null

  return (
    <div ref={containerRef} onKeyDown={onKeyDown} onBlur={onBlur} className={cn('relative inline-flex min-w-0 max-w-full flex-wrap items-center gap-2', className)}>
      <Button
        ref={triggerRef}
        type="button"
        variant="outline"
        size="sm"
        aria-haspopup="menu"
        aria-expanded={open}
        aria-controls={open ? id : undefined}
        onClick={() => setOpen((previous) => !previous)}
        disabled={!tableKey || createExport.isPending}
      >
        <Download className="mr-2 h-4 w-4" aria-hidden="true" />
        {label}
      </Button>

      {open && (
        <div
          ref={panelRef}
          id={id}
          tabIndex={-1}
          role="menu"
          aria-label={t('grid.exportOptions')}
          className={cn(gridPopupClass, 'w-72 p-2')}
        >
          {hasSelection && (
            <>
              <button
                type="button"
                role="menuitem"
                className={menuItemClass}
                disabled={!selectedExport.request || createExport.isPending}
                aria-describedby={selectedExport.reason ? selectionReasonId : undefined}
                onClick={() => startExport(selectedExport.request, 'csv')}
              >
                {grid.allMatchingSelected ? t('grid.exportMatchesCsv') : t('grid.exportSelectedCsv')}
              </button>
              <button
                type="button"
                role="menuitem"
                className={menuItemClass}
                disabled={!selectedExport.request || createExport.isPending}
                aria-describedby={selectedExport.reason ? selectionReasonId : undefined}
                onClick={() => startExport(selectedExport.request, 'xlsx')}
              >
                {grid.allMatchingSelected ? t('grid.exportMatchesExcel') : t('grid.exportSelectedExcel')}
              </button>
              {selectedExport.reason && (
                <p id={selectionReasonId} className="px-2 py-1 text-xs text-muted-foreground">{selectedExport.reason}</p>
              )}
              <div className="my-1 border-t border-border" role="separator" />
            </>
          )}
          <button
            type="button"
            role="menuitem"
            className={menuItemClass}
            disabled={grouped || createExport.isPending}
            onClick={() => startRegularExport(false, 'csv')}
          >
            {grouped ? t('grid.exportPageUngroup') : t('grid.exportPage')}
          </button>
          <button
            type="button"
            role="menuitem"
            className={menuItemClass}
            disabled={createExport.isPending}
            onClick={() => startRegularExport(true, 'csv')}
          >
            {grouped ? t('grid.exportFilteredUngroup') : t('grid.exportFiltered')}
          </button>
          <div className="my-1 border-t border-border" role="separator" />
          <button
            type="button"
            role="menuitem"
            className={menuItemClass}
            disabled={grouped || createExport.isPending}
            onClick={() => startRegularExport(false, 'xlsx')}
          >
            {grouped ? t('grid.exportPageExcelUngroup') : t('grid.exportPageExcel')}
          </button>
          <button
            type="button"
            role="menuitem"
            className={menuItemClass}
            disabled={createExport.isPending}
            onClick={() => startRegularExport(true, 'xlsx')}
          >
            {grouped ? t('grid.exportFilteredExcelUngroup') : t('grid.exportFilteredExcel')}
          </button>
        </div>
      )}

      {statusMessage && (
        <span role="status" className="max-w-full wrap-anywhere text-xs text-muted-foreground">
          {statusMessage}
        </span>
      )}
      {technicalDetail && (
        <details className="max-w-full wrap-anywhere text-xs text-muted-foreground">
          <summary>{t('common.technicalDetail')}</summary>
          <span>{technicalDetail}</span>
        </details>
      )}
      {!adapter.organizationScope && status?.status === 'Failed' && status.error && (
        <details className="max-w-full wrap-anywhere text-xs text-muted-foreground">
          <summary>{t('common.technicalDetail')}</summary>
          <span>{status.error}</span>
        </details>
      )}
      {statusQuery.isError && requestId && (
        <Button
          type="button"
          variant="outline"
          size="sm"
          onClick={() => void statusQuery.refetch()}
          disabled={statusQuery.isFetching}
        >{t('grid.retryExportStatus')}
        </Button>
      )}
      {!statusQuery.isError && status?.status === 'Completed' && status.downloadUrl && requestId && (
        <Button
          type="button"
          variant="outline"
          size="sm"
          onClick={downloadFile}
          disabled={downloading}
        >
          {isExcel ? t('grid.downloadExcel') : t('grid.downloadCsv')}
        </Button>
      )}
    </div>
  )
}
