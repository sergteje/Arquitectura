import type { ReactNode } from 'react'
import { cn } from '@/lib/utils'
import { DataGridSelectionBar } from '../selection'
import { DataGridColumnMenu } from './DataGridColumnMenu'
import { DataGridDensityMenu } from './DataGridDensityMenu'
import { DataGridSearch } from './DataGridSearch'

export interface DataGridToolbarProps {
  children?: ReactNode
  className?: string
  searchPlaceholder?: string
  showSearch?: boolean
  showColumnMenu?: boolean
  showDensity?: boolean
  showSelectionSummary?: boolean
}

export function DataGridToolbar({
  children,
  className,
  searchPlaceholder,
  showSearch = true,
  showColumnMenu = true,
  showDensity = true,
  showSelectionSummary = true,
}: DataGridToolbarProps) {
  return (
    <div
      className={cn('flex flex-wrap items-center justify-between gap-2', className)}
      role="toolbar"
      aria-label="Grid toolbar"
    >
      <div className="flex flex-wrap items-center gap-2">
        {showSearch && <DataGridSearch placeholder={searchPlaceholder} />}
        {children}
      </div>
      <div className="flex flex-wrap items-center gap-2">
        {showSelectionSummary && <DataGridSelectionBar />}
        {showColumnMenu && <DataGridColumnMenu />}
        {showDensity && <DataGridDensityMenu />}
      </div>
    </div>
  )
}
