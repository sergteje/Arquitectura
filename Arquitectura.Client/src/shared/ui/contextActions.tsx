import type { ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { ChevronRight } from 'lucide-react'

export interface BreadcrumbItem {
  label: string
  to?: string
}

/** Navigation destinations are supplied by the owning route; this component has no route policy. */
export function ContextBreadcrumb({ label, items }: { label: string; items: readonly BreadcrumbItem[] }) {
  return <nav aria-label={label}>
    <ol className="flex min-w-0 flex-wrap items-center gap-1 text-sm text-muted-foreground">
      {items.map((item, index) => {
        const current = index === items.length - 1
        return <li key={index} className="inline-flex min-w-0 items-center gap-1">
          {index > 0 && <ChevronRight className="size-3 shrink-0" aria-hidden="true"/>}
          {current ? <span aria-current="page" className="break-all font-medium text-foreground">{item.label}</span>
            : item.to ? <Link to={item.to} className="break-words rounded-sm hover:underline focus-visible:outline-2 focus-visible:outline-ring">{item.label}</Link>
            : <span className="break-words">{item.label}</span>}
        </li>
      })}
    </ol>
  </nav>
}

export function ButtonGroup({ label, children }: { label: string; children: ReactNode }) {
  return <div role="group" aria-label={label} className="inline-flex min-w-0 flex-wrap gap-1 rounded-md border bg-muted/40 p-1">{children}</div>
}
