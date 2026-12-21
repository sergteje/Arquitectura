import { useState } from 'react'
import { Download } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { cn } from '@/lib/utils'
import type { DataTableRestAdapter } from '../../adapters/rest/dataTableRestAdapter'
import { useDataGridContext } from '../../core/DataGridContext'
import { useCreateGridExport, useGridExportStatus } from '../../hooks'

export interface DataGridExportMenuProps {
  adapter?: DataTableRestAdapter
  className?: string
  label?: string
}

export function DataGridExportMenu({
  adapter,
  className,
  label = 'Export',
}: DataGridExportMenuProps) {
  const grid = useDataGridContext()
  const tableKey = grid.tableKey ?? grid.definition?.tableKey ?? ''
  const createExport = useCreateGridExport(tableKey, { adapter })
  const [open, setOpen] = useState(false)
  const [requestId, setRequestId] = useState('')
  const [createError, setCreateError] = useState<string | null>(null)
  const statusQuery = useGridExportStatus(tableKey, requestId, { adapter })

  if (!grid.definition?.capabilities.export) {
    return null
  }

  const startExport = (allFiltered: boolean) => {
    setCreateError(null)
    createExport.mutate(
      { ...grid.queryRequest, allFiltered },
      {
        onSuccess: (response) => {
          setRequestId(response.requestId)
          setOpen(false)
        },
        onError: (error) => {
          setCreateError(error.message)
        },
      },
    )
  }

  const status = statusQuery.data
  const statusMessage = createError
    ? createError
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
          className="absolute right-0 top-full z-50 mt-1 w-48 rounded-md border border-border bg-popover p-1 text-popover-foreground shadow-md"
        >
          <button
            type="button"
            role="menuitem"
            className="block w-full rounded-sm px-2 py-1.5 text-left text-sm hover:bg-accent"
            onClick={() => startExport(false)}
          >
            Export current page
          </button>
          <button
            type="button"
            role="menuitem"
            className="block w-full rounded-sm px-2 py-1.5 text-left text-sm hover:bg-accent"
            onClick={() => startExport(true)}
          >
            Export all filtered
          </button>
        </div>
      )}

      {statusMessage && (
        <span role="status" className="text-xs text-muted-foreground">
          {statusMessage}
        </span>
      )}
    </div>
  )
}
