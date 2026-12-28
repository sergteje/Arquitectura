import { useId, useState, type ReactNode } from 'react'
import { Info } from 'lucide-react'

/** Supplemental help: visible on focus/hover, toggleable on touch, dismissible with Escape. */
export function HelpTooltip({ label, children }: { label: string; children: ReactNode }) {
  const id = useId()
  const [open, setOpen] = useState(false)
  const [pinned, setPinned] = useState(false)
  function close() { setOpen(false); setPinned(false) }
  return <span className="relative inline-flex min-w-0 items-center"
    onMouseEnter={() => setOpen(true)} onMouseLeave={() => { if (!pinned) setOpen(false) }}>
    <button type="button" aria-label={label} aria-describedby={id}
      className="flex min-h-11 min-w-11 items-center justify-center rounded-md text-muted-foreground hover:bg-accent focus-visible:outline-2 focus-visible:outline-ring"
      onFocus={() => setOpen(true)} onBlur={close}
      onClick={() => { setOpen(!pinned); setPinned(!pinned) }}
      onKeyDown={event => { if (event.key === 'Escape' && open) { event.stopPropagation(); close() } }}>
      <Info className="size-4" aria-hidden="true"/>
    </button>
    <span id={id} role="tooltip" className={open
      ? 'absolute left-0 top-full z-10 w-48 max-w-[calc(100vw_-_4rem)] rounded-md border bg-popover p-2 text-xs text-popover-foreground shadow-md'
      : 'sr-only'}>{children}</span>
  </span>
}
