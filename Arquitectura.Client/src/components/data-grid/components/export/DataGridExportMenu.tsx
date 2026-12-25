import { useState } from 'react'
import { Download } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { cn } from '@/lib/utils'
import type { DataTableRestAdapter } from '../../adapters/rest/dataTableRestAdapter'
import { useDataGridContext } from '../../core/DataGridContext'
import { useCreateGridExport, useGridExportStatus, useGridAdapter } from '../../hooks'

export interface DataGridExportMenuProps {
  adapter?: DataTableRestAdapter
  className?: string
  label?: string
}

export function DataGridExportMenu({
  adapter: providedAdapter,
  className,
  label = 'Export',
}: DataGridExportMenuProps) {
  const grid = useDataGridContext()
  const adapter = useGridAdapter({ adapter: providedAdapter ?? grid.adapter })
  const tableKey = grid.tableKey ?? grid.definition?.tableKey ?? ''
  const { groupBy, groupPath: _groupPath, ...exportQuery } = grid.queryRequest
  const grouped = Boolean(groupBy?.length)
  const createExport = useCreateGridExport(tableKey, { adapter })
  const [open, setOpen] = useState(false)
  const [requestId, setRequestId] = useState('')
  const [requestedFormat, setRequestedFormat] = useState<'csv' | 'xlsx'>('csv')
  const [createError, setCreateError] = useState<string | null>(null)
  const [downloading, setDownloading] = useState(false)
  const statusQuery = useGridExportStatus(tableKey, requestId, { adapter })

  if (!grid.definition?.capabilities.export) {
    return null
  }

  const startExport = (allFiltered: boolean, format: 'csv' | 'xlsx') => {
    if (grouped && !allFiltered) return
    setCreateError(null)
    createExport.mutate(
      { ...exportQuery, allFiltered, format },
      {
        onSuccess: (response) => {
          setRequestedFormat(format)
          setRequestId(response.requestId)
          setOpen(false)
        },
        onError: (error) => {
          setCreateError(error.message)
        },
      },
    )
  }

  const downloadFile = () => {
    if (!requestId) return
    setCreateError(null)
    setDownloading(true)
    void adapter
      .downloadExport(requestId)
      .then((blob) => {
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
        setCreateError(error instanceof Error ? error.message : 'Download failed')
      })
      .finally(() => setDownloading(false))
  }

  const status = statusQuery.data
  const isExcel = status?.fileName ? status.fileName.toLowerCase().endsWith('.xlsx') : requestedFormat === 'xlsx'
  const statusMessage = createError
    ? createError
    : statusQuery.isError
      ? `Unable to retrieve export status: ${statusQuery.error.message}`
      : status
      ? status.status === 'Completed'
        ? `Export ready${status.fileName ? `: ${status.fileName}` : ''}`
        : status.status === 'Failed'
          ? `Export failed${status.error ? `: ${status.error}` : ''}`
          : 'Export in progress...'
      : requestId
        ? 'Export queued...'
        : null

  return (
    <div className={cn('relative inline-flex items-center gap-2', className)}>
      <Button
        type="button"
        variant="outline"
        size="sm"
        aria-haspopup="menu"
        aria-expanded={open}
        onClick={() => setOpen((previous) => !previous)}
        disabled={!tableKey || createExport.isPending}
      >
        <Download className="mr-2 h-4 w-4" aria-hidden="true" />
        {label}
      </Button>

      {open && (
        <div
          role="menu"
          aria-label="Export options"
          className="absolute right-0 top-full z-50 mt-1 w-72 rounded-md border border-border bg-popover p-1 text-popover-foreground shadow-md"
        >
          <button
            type="button"
            role="menuitem"
            className="block w-full rounded-sm px-2 py-1.5 text-left text-sm hover:bg-accent disabled:opacity-50"
            disabled={grouped || createExport.isPending}
            onClick={() => startExport(false, 'csv')}
          >
            {grouped ? 'Export current page (ungroup first)' : 'Export current page'}
          </button>
          <button
            type="button"
            role="menuitem"
            className="block w-full rounded-sm px-2 py-1.5 text-left text-sm hover:bg-accent"
            disabled={createExport.isPending}
            onClick={() => startExport(true, 'csv')}
          >
            {grouped ? 'Export all filtered rows (ungrouped)' : 'Export all filtered'}
          </button>
          <div className="my-1 border-t border-border" role="separator" />
          <button
            type="button"
            role="menuitem"
            className="block w-full rounded-sm px-2 py-1.5 text-left text-sm hover:bg-accent disabled:opacity-50"
            disabled={grouped || createExport.isPending}
            onClick={() => startExport(false, 'xlsx')}
          >
            {grouped ? 'Export current page (Excel, ungroup first)' : 'Export current page (Excel)'}
          </button>
          <button
            type="button"
            role="menuitem"
            className="block w-full rounded-sm px-2 py-1.5 text-left text-sm hover:bg-accent"
            disabled={createExport.isPending}
            onClick={() => startExport(true, 'xlsx')}
          >
            {grouped ? 'Export all filtered rows (Excel, ungrouped)' : 'Export all filtered (Excel)'}
          </button>
        </div>
      )}

      {statusMessage && (
        <span role="status" className="text-xs text-muted-foreground">
          {statusMessage}
        </span>
      )}
      {statusQuery.isError && requestId && (
        <Button
          type="button"
          variant="outline"
          size="sm"
          onClick={() => void statusQuery.refetch()}
          disabled={statusQuery.isFetching}
        >
          Retry export status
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
          {isExcel ? 'Download Excel' : 'Download CSV'}
        </Button>
      )}
    </div>
  )
}
