import { useId, type ReactNode } from 'react'
import { ChevronDown } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { cn } from '@/lib/utils'

/** One controlled disclosure; the feature decides whether siblings form an accordion. */
export function SectionDisclosure({ title, open, onOpenChange, disabled, children, className }: {
  title: ReactNode
  open: boolean
  onOpenChange: (open: boolean) => void
  disabled?: boolean
  children: ReactNode
  className?: string
}) {
  const id = useId()
  return <div className={cn('min-w-0 space-y-3', className)}>
    <h3 className="min-w-0">
      <Button type="button" variant="ghost" className="h-auto min-h-11 w-full justify-between gap-2 whitespace-normal px-0 text-left text-base font-semibold sm:min-h-9"
        aria-expanded={open} aria-controls={open ? id : undefined} disabled={disabled} onClick={() => onOpenChange(!open)}>
        {title}<ChevronDown aria-hidden="true" className={cn('size-4 shrink-0 motion-safe:transition-transform', open && 'rotate-180')}/>
      </Button>
    </h3>
    {open && <div id={id} className="min-w-0 space-y-4">{children}</div>}
  </div>
}
