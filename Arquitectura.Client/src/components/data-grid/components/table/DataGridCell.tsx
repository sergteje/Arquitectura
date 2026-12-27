import { useUiLocale, t } from '@/lib/uiText'
import { createElement } from 'react'
import { ChevronDown, ChevronRight } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { TableCell } from '@/components/ui/table'
import { cn } from '@/lib/utils'
import { useDataGridContext } from '../../core/DataGridContext'
import { formatTextValue, resolveEnumLabel } from '../../utils/format'
import { getCellValue } from '../../utils/values'
import { useGridGroupContext } from './GridGroupContext'
import { getGroupLevel, getGroupRowKey } from './groupRows'
import { useGridTableInstance } from './GridTableContext'
import { gridColumnPin, gridVisibleColumns } from './columnPinLayout'

export interface DataGridCellProps {
  rowId: string
  columnId: string
  className?: string
}

export function DataGridCell({ rowId, columnId, className }: DataGridCellProps) {
  useUiLocale()
  const grid = useDataGridContext()
  const groupContext = useGridGroupContext()
  const table = useGridTableInstance()
  const row = table.getRowModel().rowsById[rowId]
  if (!row) {
    return null
  }

  const definition = grid.definition?.columns.find((column) => column.key === columnId)
  const value = getCellValue(row.original, columnId)
  const pin = gridColumnPin(table, columnId)
  const alignmentClass =
    (definition?.alignment === 'right' || (!definition?.alignment && ['integer', 'decimal', 'number', 'currency', 'percentage'].includes(definition?.dataType.toLowerCase() ?? '')))
      ? 'text-right tabular-nums'
      : definition?.alignment === 'center'
        ? 'text-center'
        : 'text-left'

  if (!definition) {
    return (
      <TableCell
        tabIndex={-1}
        {...pin?.attributes}
        style={pin?.style}
        className={cn(alignmentClass, 'focus-visible:outline-2 focus-visible:outline-ring focus-visible:outline-offset-[-2px]', pin?.className, className)}
      >
        {formatTextValue(value)}
      </TableCell>
    )
  }

  const renderer = grid.renderers.resolve(definition.renderer, definition.key)
  const width = grid.visual.columnSizing[definition.key] ?? definition.width ?? undefined

  const isGroupRow = row.original.__count !== undefined
  const isDetailRow = row.original.__detail === true
  const detailLevel =
    typeof row.original.__detailLevel === 'number' ? row.original.__detailLevel : 0
  const detailNotice =
    typeof row.original.__detailNotice === 'string' ? row.original.__detailNotice : null
  const visibleColumns = gridVisibleColumns(table)
  const isFirstVisibleColumn = visibleColumns[0]?.id === columnId
  const groupLevel = getGroupLevel(row.original)
  const groupColumnKey = grid.query.groupBy[groupLevel]
  const groupColumnHidden = isGroupRow && grid.visual.columnVisibility[groupColumnKey] === false
  const isGroupKey = isGroupRow && (groupColumnKey === columnId || (groupColumnHidden && isFirstVisibleColumn))
  const groupDefinition = groupColumnHidden && isFirstVisibleColumn
    ? grid.definition?.columns.find((column) => column.key === groupColumnKey)
    : definition
  const groupValue = row.original[groupColumnKey]
  const groupLabel = groupValue === null || groupValue === undefined
    ? t('grid.null')
    : groupValue === '' ? t('grid.emptyValue') : groupDefinition ? resolveEnumLabel(groupDefinition, groupValue) : String(groupValue)
  const groupKey = isGroupRow ? getGroupRowKey(row.original, grid.query.groupBy) : ''
  const hasGroupChildren = isGroupRow && groupContext.hasChildren(groupKey)
  const isCollapsed = isGroupRow && groupContext.isCollapsed(groupKey)
  const isLeafExpanded =
    isGroupRow && !hasGroupChildren && groupContext.isLeafExpanded(groupKey)
  const isLeafLoading =
    isGroupRow && !hasGroupChildren && groupContext.isLeafLoading(groupKey)
  const renderedValue = createElement(renderer, {
    value,
    row: row.original,
    column: definition,
    context: { tableKey: grid.definition?.tableKey },
  })
  const renderedGroupValue = groupColumnHidden && isFirstVisibleColumn && groupDefinition
    ? createElement(grid.renderers.resolve(groupDefinition.renderer, groupDefinition.key), {
        value: groupValue,
        row: row.original,
        column: groupDefinition,
        context: { tableKey: grid.definition?.tableKey },
      })
    : renderedValue
  const canExpand = row.getCanExpand()
  const isExpanded = canExpand && row.getIsExpanded()
  const GroupChevron = isCollapsed ? ChevronRight : ChevronDown
  const LeafChevron = isLeafExpanded ? ChevronDown : ChevronRight
  const RowChevron = isExpanded ? ChevronDown : ChevronRight
  const content = detailNotice ? (
    isFirstVisibleColumn ? (
      <span role={row.original.__detailError === true ? 'alert' : 'status'} className="wrap-anywhere text-xs italic text-muted-foreground">
        {detailNotice}
      </span>
    ) : null
  ) : isGroupKey ? (
    <span
      className="inline-flex items-center gap-1.5"
      style={{ marginInlineStart: `${groupLevel}rem` }}
    >
      {hasGroupChildren ? (
        <Button
          type="button"
          variant="ghost"
          size="icon"
          className="size-7 shrink-0"
          aria-label={t(isCollapsed ? 'grid.expandGroup' : 'grid.collapseGroup', { name: groupLabel })}
          aria-expanded={!isCollapsed}
          onClick={() => groupContext.toggle(groupKey)}
        >
          <GroupChevron className="size-4" aria-hidden="true" />
        </Button>
      ) : (
        <Button
          type="button"
          variant="ghost"
          size="icon"
          className="size-7 shrink-0"
          aria-label={t(isLeafExpanded ? 'grid.collapseGroup' : 'grid.expandGroup', { name: groupLabel })}
          aria-expanded={isLeafExpanded}
          aria-busy={isLeafLoading || undefined}
          onClick={() => groupContext.toggleLeaf(groupKey)}
        >
          <LeafChevron className="size-4" aria-hidden="true" />
        </Button>
      )}
      {groupColumnHidden && <span>{groupDefinition?.title ?? groupColumnKey}:</span>}
      {groupValue === null || groupValue === undefined || groupValue === '' ? groupLabel : renderedGroupValue}
      <span className="rounded-full bg-background px-2 py-0.5 text-xs font-medium text-muted-foreground">
        ({String(row.original.__count)})
      </span>
    </span>
  ) : isDetailRow ? (
    isFirstVisibleColumn ? (
      <span
        className="inline-flex items-center gap-1"
        style={{ marginInlineStart: `${detailLevel + 1}rem` }}
      >
        <span aria-hidden="true" className="text-muted-foreground">
          ↳
        </span>
        {renderedValue}
      </span>
    ) : (
      renderedValue
    )
  ) : (canExpand || row.depth > 0) && isFirstVisibleColumn ? (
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
          aria-label={t(isExpanded ? 'grid.collapseRow' : 'grid.expandRow', { id: rowId })}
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
      tabIndex={-1}
      className={cn(alignmentClass, 'focus-visible:outline-2 focus-visible:outline-ring focus-visible:outline-offset-[-2px]', pin?.className, className)}
      {...pin?.attributes}
      style={{ ...(width ? { width: `${width}px` } : undefined), ...pin?.style }}
      data-column-key={definition.key}
    >
      {content}
    </TableCell>
  )
}
