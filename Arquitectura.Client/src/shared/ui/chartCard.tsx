import { useId, type ReactNode } from 'react'
import { Card, CardContent, CardHeader } from '@/components/ui/card'

type Series = { label: string; color: string; dashed?: boolean }
/** The visual layer is separate from the equivalent data table and can remain lazy. */
export function ChartCard({ title, summary, series, children, detailId, detailLabel }: {
  title: string; summary: string; series: readonly Series[]; children: ReactNode; detailId: string; detailLabel: string
}) {
  const heading = useId()
  return <Card className="min-w-0 shadow-none" role="group" aria-labelledby={heading}>
    <CardHeader className="space-y-2 p-4 pb-2">
      <h3 id={heading} className="font-semibold tracking-tight">{title}</h3>
      <p className="text-sm text-muted-foreground">{summary}</p>
      <ul className="flex flex-wrap gap-x-4 gap-y-1 text-xs text-muted-foreground">
        {series.map(item => <li key={item.label} className="flex items-center gap-2">
          <span aria-hidden="true" className="inline-block w-3.5 border-t-3" style={{ borderColor: item.color, borderStyle: item.dashed ? 'dashed' : 'solid' }}/>{item.label}
        </li>)}
      </ul>
    </CardHeader>
    <CardContent className="min-w-0 p-4 pt-2">
      {/* ResizeObserver can briefly retain the old plot width on viewport shrink.
          Clip only horizontal chart overflow, not the detail table or vertical tooltip. */}
      <div className="h-60 min-w-0 overflow-x-clip">{children}</div>
      <a href={'#' + detailId} className="inline-flex min-h-9 items-center rounded-sm text-sm font-medium text-primary underline-offset-4 hover:underline focus-visible:outline-2 focus-visible:outline-ring">{detailLabel}</a>
    </CardContent>
  </Card>
}
