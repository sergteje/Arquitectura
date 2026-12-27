import type { ReactNode } from 'react'
import { cn } from '@/lib/utils'

export type StatusTone = 'neutral' | 'info' | 'success' | 'warning' | 'destructive'

const toneClasses: Record<StatusTone, string> = {
  neutral: 'bg-muted text-muted-foreground',
  info: 'bg-info-muted text-info',
  success: 'bg-success-muted text-success',
  warning: 'bg-warning-muted text-warning',
  destructive: 'bg-destructive-muted text-destructive',
}

/** Textual state is always present; tones supplement it rather than replace it. */
export function StatusBadge({ tone, children, className }: { tone: StatusTone; children: ReactNode; className?: string }) {
  return <span data-status-tone={tone} className={cn(
    'inline-flex max-w-full items-center rounded-full px-2 py-1 text-xs font-medium break-words',
    toneClasses[tone], className,
  )}>{children}</span>
}

/** Keep announcement semantics explicit at the caller; badges never announce on their own. */
export function InlineFeedback({ tone, role, children, className }: {
  tone: StatusTone; role: 'status' | 'alert'; children: ReactNode; className?: string
}) {
  return <p role={role} data-feedback-tone={tone} className={cn(
    'min-w-0 rounded-md px-3 py-2 text-sm break-words',
    toneClasses[tone], className,
  )}>{children}</p>
}

/** Shared panel surface; the feature still owns its heading and controls. */
export function OperationalPanel({ density = 'comfortable', children, ...props }: {
  density?: 'compact' | 'comfortable'; children: ReactNode; 'aria-label': string
}) {
  return <section {...props} data-panel-density={density} className={cn(
    'min-w-0 rounded-lg border border-border bg-card p-4',
    density === 'compact' ? 'space-y-3' : 'space-y-4',
  )}>{children}</section>
}
