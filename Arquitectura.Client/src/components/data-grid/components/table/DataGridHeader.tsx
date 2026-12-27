import { useUiLocale, t } from '@/lib/uiText'
import { ArrowDown, ArrowUp, ArrowUpDown } from 'lucide-react'
import { TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'
import { SelectionCheckbox } from '../selection/SelectionCheckbox'
import { ColumnResizer } from './ColumnResizer'
import { useGridTableInstance } from './GridTableContext'
import { gridAuxiliaryPin, gridColumnPin, gridVisibleColumns } from './columnPinLayout'

export interface DataGridHeaderProps {
  showSelection?: boolean
  showActions?: boolean
  actionsLabel?: string
  className?: string
}

export function DataGridHeader({
  showSelection = false,
  showActions = false,
  actionsLabel = t('grid.actions'),
  className,
}: DataGridHeaderProps) {
  useUiLocale()
  const grid = useDataGridContext()
  const table = useGridTableInstance()
  const visibleColumns = gridVisibleColumns(table)
  const selectionPin = gridAuxiliaryPin(table, 'start', true)
  const actionsPin = gridAuxiliaryPin(table, 'end', true)
  const pageItems = grid.data?.items ?? []
  const pageRowIds = pageItems.map((row, index) => grid.getRowId(row, index))
  const selectedOnPage = pageRowIds.filter(
    (rowId) => grid.selection.rowSelection[rowId] === true,
  ).length
  const allPageSelected = grid.allMatchingSelected || (pageRowIds.length > 0 && selectedOnPage === pageRowIds.length)
  const somePageSelected = selectedOnPage > 0 && !allPageSelected

  return (
    <TableHeader className={cn('sticky top-0 z-10 bg-muted text-foreground shadow-sm', className)}>
      <TableRow className="hover:bg-transparent">
        {showSelection && (
          <TableHead {...selectionPin?.attributes} style={selectionPin?.style} className={cn("w-10 p-0!", selectionPin?.className)}>
            <SelectionCheckbox
              checked={allPageSelected}
              indeterminate={somePageSelected}
              onCheckedChange={(checked) => grid.selectPageRows(checked)}
              ariaLabel={t('grid.selectPage')}
              disabled={pageRowIds.length === 0 || grid.allMatchingSelected || grid.isFetching}
            />
          </TableHead>
        )}
        {visibleColumns.map((column) => {
          const definition = grid.definition?.columns.find(
            (candidate) => candidate.key === column.id,
          )
          const title = definition?.title ?? column.id
          const sortEntry = grid.query.sorting.find((entry) => entry.id === column.id)
          const sortable = Boolean(definition?.sortable)
            && (grid.query.groupBy.length === 0 || grid.query.groupBy.includes(column.id))
          const ariaSort = sortable
            ? sortEntry
              ? sortEntry.desc
                ? 'descending'
                : 'ascending'
              : 'none'
            : undefined
          const width = grid.visual.columnSizing[column.id] ?? definition?.width ?? undefined
          const pin = gridColumnPin(table, column.id, true)

          return (
            <TableHead
              key={column.id}
              aria-label={title}
              aria-sort={ariaSort}
              {...pin?.attributes}
              style={{ ...(width ? { width: `${width}px` } : undefined), ...pin?.style }}
              className={cn(
                'relative pr-3 text-foreground',
                definition?.alignment === 'right' && 'text-right',
                definition?.alignment === 'center' && 'text-center',
                pin?.className,
              )}
            >
              {sortable ? (
                <button
                  type="button"
                  onClick={() => grid.toggleSort(column.id)}
                  className="inline-flex min-h-6 items-center gap-1 rounded-sm font-medium hover:text-primary focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                  aria-label={t('grid.sortBy', { column: title })}
                >
                  <span className="text-pretty">{title}</span>
                  {sortEntry ? (
                    sortEntry.desc ? (
                      <ArrowDown className="h-3.5 w-3.5" aria-hidden="true" />
                    ) : (
                      <ArrowUp className="h-3.5 w-3.5" aria-hidden="true" />
                    )
                  ) : (
                    <ArrowUpDown className="h-3.5 w-3.5 opacity-50" aria-hidden="true" />
                  )}
                </button>
              ) : (
                <span className="font-medium">{title}</span>
              )}
              {definition && <ColumnResizer column={definition} />}
            </TableHead>
          )
        })}
        {showActions && (
          <TableHead {...actionsPin?.attributes} style={actionsPin?.style} className={cn("text-right", actionsPin?.className)}>{actionsLabel}</TableHead>
        )}
      </TableRow>
    </TableHeader>
  )
}
