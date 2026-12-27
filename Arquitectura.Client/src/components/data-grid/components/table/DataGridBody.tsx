import { useUiLocale, t } from '@/lib/uiText'
import { useLayoutEffect, useRef, type KeyboardEvent, type MouseEvent, type ReactNode, type RefObject } from 'react'
import { useDataGridContext } from '../../core/DataGridContext'
import { setRowsSelection } from '../../engine/selectionEngine'
import { useVirtualizer } from '@tanstack/react-virtual'
import { TableBody } from '@/components/ui/table'
import { useGridTableInstance } from './GridTableContext'
import { DataGridRow } from './DataGridRow'
import { focusGridCell } from './columnPinLayout'

export interface DataGridBodyProps {
  showSelection?: boolean
  onRowActivate?: (row: Record<string, unknown>) => void
  rowActions?: (row: Record<string, unknown>) => ReactNode
  actionsLabel?: string
  className?: string
  virtualize?: boolean
  rowHeight?: number
  scrollRef?: RefObject<HTMLDivElement | null>
}

export function DataGridBody({
  showSelection = false,
  onRowActivate,
  rowActions,
  actionsLabel,
  className,
  virtualize = false,
  rowHeight = 44,
  scrollRef,
}: DataGridBodyProps) {
  useUiLocale()
  const grid = useDataGridContext()
  const table = useGridTableInstance()
  const rows = table.getRowModel().rows
  // TanStack Virtual returns non-memoizable helpers; React Compiler skips this component safely.
  // eslint-disable-next-line react-hooks/incompatible-library
  const virtualizer = useVirtualizer({
    count: rows.length,
    getScrollElement: () => scrollRef?.current ?? null,
    estimateSize: () => rowHeight,
    getItemKey: (index) => rows[index]?.id ?? index,
    overscan: 4,
    enabled: virtualize && Boolean(scrollRef),
    initialRect: { width: 800, height: 400 },
  })

  const bodyRef = useRef<HTMLTableSectionElement>(null)
  const pending = useRef<{ page: number; index: number; column: number } | null>(null)
  const anchor = useRef<{ page: number; id: string } | null>(null)

  function cellAt(index: number, column: number) {
    const rowId = rows[index]?.id
    const row = Array.from(bodyRef.current?.querySelectorAll<HTMLTableRowElement>('tr[data-grid-row-id]') ?? [])
      .find((element) => element.dataset.gridRowId === rowId)
    const cells = row?.querySelectorAll<HTMLTableCellElement>('td[data-column-key]')
    return cells?.[Math.min(column, cells.length - 1)]
  }

  function focusCell(index: number, column: number) {
    const cell = cellAt(index, column)
    if (cell) {
      focusGridCell(cell, scrollRef?.current ?? null)
      pending.current = null
    } else if (virtualize) {
      pending.current = { page: grid.query.page, index, column }
      bodyRef.current?.focus({ preventScroll: true })
      virtualizer.scrollToIndex(index, { align: 'auto' })
    }
  }

  useLayoutEffect(() => {
    const target = pending.current
    if (!target || grid.isFetching || grid.data?.page !== target.page) return
    // Do not steal focus after the person has left the grid.
    if (!bodyRef.current?.contains(document.activeElement)) {
      pending.current = null
      return
    }
    const index = target.index < 0 ? rows.length - 1 : Math.min(target.index, rows.length - 1)
    if (index >= 0) focusCell(index, target.column)
  })

  function select(index: number, range: boolean, additive: boolean) {
    const row = rows[index]
    if (!showSelection || grid.allMatchingSelected || grid.isFetching || !row || row.depth !== 0) return
    const anchorIndex = anchor.current?.page === grid.query.page
      ? rows.findIndex((entry) => entry.id === anchor.current?.id) : -1
    if (range && anchorIndex >= 0) {
      const ids = rows.slice(Math.min(index, anchorIndex), Math.max(index, anchorIndex) + 1)
        .filter((entry) => entry.depth === 0).map((entry) => entry.id)
      grid.setRowSelectionState(setRowsSelection(additive ? grid.selection.rowSelection : {}, ids, true))
    } else {
      grid.toggleRowSelection(row.id)
      anchor.current = { page: grid.query.page, id: row.id }
    }
  }

  function position(target: EventTarget | null) {
    if (!(target instanceof HTMLElement)) return null
    const cell = target.closest<HTMLTableCellElement>('td[data-column-key]')
    const row = cell?.closest<HTMLTableRowElement>('tr[data-grid-row-id]')
    if (!cell || !row || target.closest('button,input,select,textarea,a,[role=button],[contenteditable=true]')) return null
    const index = rows.findIndex((entry) => entry.id === row.dataset.gridRowId)
    const column = Array.from(row.querySelectorAll('td[data-column-key]')).indexOf(cell)
    return index >= 0 ? { index, column } : null
  }

  function onKeyDown(event: KeyboardEvent<HTMLTableSectionElement>) {
    if (event.key === 'Tab') return
    if (event.target === bodyRef.current) {
      if (['ArrowDown', 'ArrowUp', 'ArrowLeft', 'ArrowRight', 'Enter'].includes(event.key)) {
        event.preventDefault()
        focusCell(0, 0)
      }
      return
    }
    const current = position(event.target)
    if (!current || grid.isFetching) return
    const { index, column } = current
    if (event.key === 'Escape') {
      event.preventDefault()
      grid.clearSelection()
      anchor.current = null
    } else if (event.key === ' ') {
      event.preventDefault()
      select(index, event.shiftKey, event.ctrlKey || event.metaKey)
    } else if (event.key === 'Enter' && onRowActivate && !rows[index].original.__count && !rows[index].original.__detail) {
      event.preventDefault()
      onRowActivate(rows[index].original)
    } else if (['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown'].includes(event.key)) {
      event.preventDefault()
      const deltaRow = event.key === 'ArrowDown' ? 1 : event.key === 'ArrowUp' ? -1 : 0
      const next = index + deltaRow
      const nextColumn = Math.max(0, column + (event.key === 'ArrowRight' ? 1 : event.key === 'ArrowLeft' ? -1 : 0))
      if (next >= 0 && next < rows.length) {
        if (event.shiftKey && deltaRow && showSelection && !grid.allMatchingSelected) {
          if (anchor.current?.page !== grid.query.page || !rows.some((entry) => entry.id === anchor.current?.id)) {
            anchor.current = { page: grid.query.page, id: rows[index].id }
          }
          select(next, true, event.ctrlKey || event.metaKey)
        }
        focusCell(next, nextColumn)
      } else if (!event.shiftKey && grid.query.groupBy.length === 0 && !grid.getChildRows) {
        const page = grid.query.page + deltaRow
        if (page >= 1 && page <= (grid.data?.totalPages ?? 1)) {
          pending.current = { page, index: deltaRow > 0 ? 0 : -1, column }
          bodyRef.current?.focus({ preventScroll: true })
          grid.setPage(page)
        }
      }
    }
  }

  function onClick(event: MouseEvent<HTMLTableSectionElement>) {
    const current = position(event.target)
    if (!current) return
    if (event.shiftKey || event.ctrlKey || event.metaKey) {
      event.preventDefault()
      select(current.index, event.shiftKey, event.ctrlKey || event.metaKey)
    }
    focusCell(current.index, current.column)
  }

  const bodyProps = {
    ref: bodyRef,
    tabIndex: 0,
    'aria-label': t('grid.keyboardHint'),
    onKeyDown,
    onClick,
    className,
  }

  const virtualItems = virtualize && scrollRef ? virtualizer.getVirtualItems() : []
  if (virtualize && scrollRef) {
    // A hidden or not-yet-measured viewport must never fall back to the full result.
    const indexes = virtualItems.length > 0
      ? virtualItems.map((item) => item.index)
      : rows.slice(0, 12).map((_, index) => index)
    const first = virtualItems[0]
    const last = virtualItems[virtualItems.length - 1]
    const paddingTop = first?.start ?? 0
    const paddingBottom = Math.max(0, virtualizer.getTotalSize() - (last?.end ?? indexes.length * rowHeight))

    return (
      <TableBody {...bodyProps}>
        <tr aria-hidden="true" style={{ height: `${paddingTop}px` }} />
        {indexes.map((index) => {
          const row = rows[index]
          if (!row) {
            return null
          }
          return (
            <DataGridRow
              key={row.id}
              rowId={row.id}
              virtualIndex={index}
              measureElement={virtualizer.measureElement}
              showSelection={showSelection}
              rowActions={rowActions}
              actionsLabel={actionsLabel}
            />
          )
        })}
        <tr aria-hidden="true" style={{ height: `${paddingBottom}px` }} />
      </TableBody>
    )
  }

  return (
    <TableBody {...bodyProps}>
      {rows.map((row) => (
        <DataGridRow
          key={row.id}
          rowId={row.id}
          showSelection={showSelection}
          rowActions={rowActions}
          actionsLabel={actionsLabel}
        />
      ))}
    </TableBody>
  )
}
