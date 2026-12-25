import type { ReactNode, RefObject } from 'react'
import { useVirtualizer } from '@tanstack/react-virtual'
import { TableBody } from '@/components/ui/table'
import { useGridTableInstance } from './GridTableContext'
import { DataGridRow } from './DataGridRow'

export interface DataGridBodyProps {
  showSelection?: boolean
  rowActions?: (row: Record<string, unknown>) => ReactNode
  actionsLabel?: string
  className?: string
  virtualize?: boolean
  rowHeight?: number
  scrollRef?: RefObject<HTMLDivElement | null>
}

export function DataGridBody({
  showSelection = false,
  rowActions,
  actionsLabel,
  className,
  virtualize = false,
  rowHeight = 44,
  scrollRef,
}: DataGridBodyProps) {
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
      <TableBody className={className}>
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
    <TableBody className={className}>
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
