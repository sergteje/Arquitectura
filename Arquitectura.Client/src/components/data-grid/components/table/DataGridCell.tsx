import { createElement } from 'react'
import { ChevronDown, ChevronRight } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { TableCell } from '@/components/ui/table'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'
import { formatTextValue } from '../../utils/format'
import { getCellValue } from '../../utils/values'
import { useGridGroupContext } from './GridGroupContext'
import { getGroupLevel, getGroupRowKey } from './groupRows'
import { useGridTableInstance } from './GridTableContext'

export interface DataGridCellProps {
  rowId: string
  columnId: string
  className?: string
}

export function DataGridCell({ rowId, columnId, className }: DataGridCellProps) {
  const grid = useDataGridContext()
  const groupContext = useGridGroupContext()
  const table = useGridTableInstance()
  const row = table.getRowModel().rows.find((candidate) => candidate.id === rowId)
  if (!row) {
    return null
  }

  const definition = grid.definition?.columns.find((column) => column.key === columnId)
  const value = getCellValue(row.original, columnId)
  const alignmentClass =
    definition?.alignment === 'right'
      ? 'text-right'
      : definition?.alignment === 'center'
        ? 'text-center'
        : 'text-left'

  if (!definition) {
    return (
      <TableCell className={cn(alignmentClass, className)}>
        {formatTextValue(value)}
      </TableCell>
    )
  }

  const renderer = grid.renderers.resolve(definition.renderer, definition.key)
  const width = grid.visual.columnSizing[definition.key] ?? definition.width ?? undefined

  const isGroupRow = row.original.__count !== undefined
  const groupLevel = getGroupLevel(row.original)
  const isGroupKey = isGroupRow && grid.query.groupBy[groupLevel] === columnId
  const groupKey = isGroupRow ? getGroupRowKey(row.original, grid.query.groupBy) : ''
  const hasGroupChildren = isGroupRow && groupContext.hasChildren(groupKey)
  const isCollapsed = isGroupRow && groupContext.isCollapsed(groupKey)
  const renderedValue = createElement(renderer, {
    value,
    row: row.original,
    column: definition,
    context: { tableKey: grid.definition?.tableKey },
  })
  const canExpand = row.getCanExpand()
  const isExpanded = canExpand && row.getIsExpanded()
  const GroupChevron = isCollapsed ? ChevronRight : ChevronDown
  const RowChevron = isExpanded ? ChevronDown : ChevronRight
  const content = isGroupKey ? (
    <span
      className="inline-flex items-center gap-1.5"
      style={{ marginInlineStart: `${groupLevel}rem` }}
    >
      {hasGroupChildren && (
        <Button
          type="button"
          variant="ghost"
          size="icon"
          className="size-7 shrink-0"
          aria-label={`${isCollapsed ? 'Expand' : 'Collapse'} group ${String(row.original[columnId] ?? '')}`}
          aria-expanded={!isCollapsed}
          onClick={() => groupContext.toggle(groupKey)}
        >
          <GroupChevron className="size-4" aria-hidden="true" />
        </Button>
      )}
      {renderedValue}
      <span className="text-xs font-normal text-muted-foreground">
        ({String(row.original.__count)})
      </span>
    </span>
  ) : (canExpand || row.depth > 0) && table.getVisibleLeafColumns()[0]?.id === columnId ? (
    <span
      className="inline-flex items-center gap-1"
      style={{ marginInlineStart: `${row.depth}rem` }}
    >
      {canExpand && (
        <Button
          type="button"
          variant="ghost"
          size="icon"
          className="size-7 shrink-0"
          aria-label={`${isExpanded ? 'Collapse' : 'Expand'} row ${rowId}`}
          aria-expanded={isExpanded}
          onClick={() => row.toggleExpanded()}
        >
          <RowChevron className="size-4" aria-hidden="true" />
        </Button>
      )}
      {renderedValue}
    </span>
  ) : (
    renderedValue
  )

  return (
    <TableCell
      className={cn(alignmentClass, className)}
      style={width ? { width: `${width}px` } : undefined}
      data-column-key={definition.key}
    >
      {content}
    </TableCell>
  )
}
