import { useUiLocale, t } from '@/lib/uiText'
import { Button } from '@/components/ui/button'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'

export interface DataGridGroupMenuProps {
  label?: string
  className?: string
}

const selectClass =
  'h-9 max-w-full rounded-md border border-input bg-card px-2 text-sm focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background'

export function DataGridGroupMenu({ label = t('grid.groupBy'), className }: DataGridGroupMenuProps) {
  useUiLocale()
  const grid = useDataGridContext()
  const columns = grid.definition?.columns ?? []

  if (columns.length === 0) {
    return null
  }

  const groupBy = grid.query.groupBy
  const used = new Set(groupBy)
  const updateLevel = (index: number, columnKey: string) => {
    if (columnKey === '') {
      grid.setGroupBy(groupBy.filter((_, position) => position !== index))
      return
    }
    const next = [...groupBy]
    next[index] = columnKey
    grid.setGroupBy(next)
  }
  const moveUp = (index: number) => {
    const next = [...groupBy]
    ;[next[index - 1], next[index]] = [next[index], next[index - 1]]
    grid.setGroupBy(next)
  }
  const addLevel = () => {
    const nextColumn = columns.find((column) => !used.has(column.key))
    if (nextColumn) {
      grid.setGroupBy([...groupBy, nextColumn.key])
    }
  }

  return (
    <div className={cn('inline-flex min-w-0 max-w-full flex-wrap items-center gap-2', className)}>
      <label className="inline-flex min-w-0 max-w-full items-center gap-2 text-sm">
        <span className="sr-only">{label}</span>
        <select
          aria-label={label}
          className={selectClass}
          value={groupBy[0] ?? ''}
          onChange={(event) => grid.setGroupBy(event.target.value === '' ? [] : [event.target.value])}
        >
          <option value="">{t('common.none')}</option>
          {columns.map((column) => (
            <option key={column.key} value={column.key}>
              {column.title}
            </option>
          ))}
        </select>
      </label>
      {groupBy.slice(1).map((key, offset) => {
        const index = offset + 1
        return (
          <span key={index} className="inline-flex min-w-0 max-w-full flex-wrap items-center gap-1">
            <select
              aria-label={t('grid.groupLevel', { n: index + 1 })}
              className={selectClass}
              value={key}
              onChange={(event) => updateLevel(index, event.target.value)}
            >
              {columns
                .filter((column) => column.key === key || !used.has(column.key))
                .map((column) => (
                  <option key={column.key} value={column.key}>
                    {column.title}
                  </option>
                ))}
            </select>
            {index > 0 && (
              <Button
                type="button"
                variant="ghost"
                size="sm"
                aria-label={t('grid.moveGroupUp', { n: index + 1 })}
                onClick={() => moveUp(index)}
              >{t('grid.up')}
              </Button>
            )}
            <Button
              type="button"
              variant="ghost"
              size="sm"
              aria-label={t('grid.removeGroupLevel', { n: index + 1 })}
              onClick={() => updateLevel(index, '')}
            >{t('common.remove')}
            </Button>
          </span>
        )
      })}
      {groupBy.length > 0
        && groupBy.length < 3
        && columns.some((column) => !used.has(column.key)) && (
          <Button
            type="button"
            variant="outline"
            size="sm"
            aria-label={t('grid.addGroupingLevel')}
            onClick={addLevel}
          >{t('grid.addLevel')}
          </Button>
        )}
    </div>
  )
}
