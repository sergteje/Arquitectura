import { useUiLocale, t } from '@/lib/uiText'
import { useRef, type ReactNode } from 'react'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'
import { DataGridExportMenu } from '../export'
import {
  DataGridBulkActions,
  DataGridSelectionBar,
  type DataGridBulkSelection,
} from '../selection'
import { DataGridViewMenu } from '../views'
import { DataGridColumnMenu } from './DataGridColumnMenu'
import { DataGridDensityMenu } from './DataGridDensityMenu'
import { DataGridGroupMenu } from './DataGridGroupMenu'
import { DataGridSearch } from './DataGridSearch'

export interface DataGridToolbarProps {
  children?: ReactNode
  className?: string
  searchPlaceholder?: string
  showSearch?: boolean
  showColumnMenu?: boolean
  showDensity?: boolean
  showGrouping?: boolean
  showSelectionSummary?: boolean
  showViews?: boolean
  showExport?: boolean
  bulkActions?: ReactNode | ((selection: DataGridBulkSelection) => ReactNode)
}

export function DataGridToolbar({
  children,
  className,
  searchPlaceholder,
  showSearch = true,
  showColumnMenu = true,
  showDensity = true,
  showGrouping = true,
  showSelectionSummary = true,
  showViews = true,
  showExport = true,
  bulkActions,
}: DataGridToolbarProps) {
  useUiLocale()
  const grid = useDataGridContext()
  const toolbarRef = useRef<HTMLDivElement>(null)

  const hasSelection = grid.selectedRowCount > 0
  const canExport = showExport && grid.definition?.capabilities.export

  return (
    <div
      className={cn('flex min-w-0 flex-wrap items-center gap-2 rounded-lg border border-border bg-card p-2.5', className)}
      ref={toolbarRef}
      tabIndex={-1}
      role="toolbar"
      aria-label={t('grid.toolbar')}
    >
      <div className="flex min-w-0 flex-wrap items-center gap-2 max-sm:basis-full">
        {showSearch && <DataGridSearch placeholder={searchPlaceholder} />}
        {children}
      </div>
      <div className="flex min-w-0 flex-wrap items-center gap-2 sm:ml-auto">
        {showViews && grid.tableKey && <DataGridViewMenu adapter={grid.adapter} />}
        {showGrouping && <DataGridGroupMenu />}
        {showColumnMenu && <DataGridColumnMenu />}
        {showDensity && <DataGridDensityMenu />}
      </div>
      {/* The export menu remains mounted while its row moves, preserving job status on selection changes. */}
      {(hasSelection || canExport) && (
        <div className={cn('flex min-w-0 flex-wrap items-center gap-2', hasSelection && 'basis-full rounded-md border border-border bg-accent p-2')}>
          {hasSelection && showSelectionSummary && <DataGridSelectionBar onClearFocus={() => toolbarRef.current?.focus()} />}
          {canExport && <DataGridExportMenu adapter={grid.adapter} />}
          {hasSelection && bulkActions !== undefined && (
            <DataGridBulkActions>{bulkActions}</DataGridBulkActions>
          )}
        </div>
      )}
    </div>
  )
}
