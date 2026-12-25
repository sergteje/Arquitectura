import type { ReactNode } from 'react'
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
  const grid = useDataGridContext()

  return (
    <div
      className={cn('space-y-2', className)}
      role="toolbar"
      aria-label="Grid toolbar"
    >
      <div className="flex flex-wrap items-center justify-between gap-2 rounded-md border border-border bg-card p-2">
        <div className="flex flex-wrap items-center gap-2">
          {showSearch && <DataGridSearch placeholder={searchPlaceholder} />}
          {children}
        </div>
        <div className="flex flex-wrap items-center gap-2">
          {showViews && grid.tableKey && <DataGridViewMenu adapter={grid.adapter} />}
          {showExport && grid.definition?.capabilities.export && (
            <DataGridExportMenu adapter={grid.adapter} />
          )}
          {showGrouping && <DataGridGroupMenu />}
          {showColumnMenu && <DataGridColumnMenu />}
          {showDensity && <DataGridDensityMenu />}
        </div>
      </div>
      {grid.selectedRowCount > 0 && (
        <div className="flex flex-wrap items-center gap-2">
          {showSelectionSummary && <DataGridSelectionBar />}
          {bulkActions !== undefined && (
            <DataGridBulkActions>{bulkActions}</DataGridBulkActions>
          )}
          {showExport && grid.definition?.capabilities.export && (
            <span className="text-xs text-muted-foreground">Export menu: current page or all filtered rows, not selected IDs.</span>
          )}
        </div>
      )}
    </div>
  )
}
