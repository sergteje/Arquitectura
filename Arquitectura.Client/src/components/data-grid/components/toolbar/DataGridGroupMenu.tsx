import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'

export interface DataGridGroupMenuProps {
  label?: string
  className?: string
}

const selectClass =
  'h-9 rounded-md border border-input bg-transparent px-2 text-sm shadow-sm focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring'

export function DataGridGroupMenu({ label = 'Group by', className }: DataGridGroupMenuProps) {
  const grid = useDataGridContext()
  const columns = grid.definition?.columns ?? []

  if (columns.length === 0) {
    return null
  }

  return (
    <label className={cn('inline-flex items-center gap-2 text-sm', className)}>
      <span className="sr-only">{label}</span>
      <select
        aria-label={label}
        className={selectClass}
        value={grid.query.groupBy ?? ''}
        onChange={(event) => grid.setGroupBy(event.target.value === '' ? null : event.target.value)}
      >
        <option value="">None</option>
        {columns.map((column) => (
          <option key={column.key} value={column.key}>
            {column.title}
          </option>
        ))}
      </select>
    </label>
  )
}
