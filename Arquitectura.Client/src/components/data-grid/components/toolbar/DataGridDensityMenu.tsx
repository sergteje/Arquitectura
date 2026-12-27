import { useUiLocale, t } from '@/lib/uiText'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'
import type { GridDensity } from '../../types/grid'

export interface DataGridDensityMenuProps {
  label?: string
  className?: string
}

const densityOptions = (): { value: GridDensity; label: string }[] => [
  { value: 'compact', label: t('grid.compact') },
  { value: 'comfortable', label: t('grid.comfortable') },
  { value: 'spacious', label: t('grid.spacious') },
]

export function DataGridDensityMenu({ label = t('grid.density'), className }: DataGridDensityMenuProps) {
  useUiLocale()
  const grid = useDataGridContext()

  return (
    <label className={cn('inline-flex items-center gap-2 text-sm', className)}>
      <span className="sr-only">{label}</span>
      <select
        aria-label={label}
        value={grid.visual.density}
        onChange={(event) => grid.setDensity(event.target.value as GridDensity)}
        className="h-9 max-w-full rounded-md border border-input bg-card px-2 text-sm shadow-sm focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background"
      >
        {densityOptions().map((option) => (
          <option key={option.value} value={option.value}>
            {option.label}
          </option>
        ))}
      </select>
    </label>
  )
}
