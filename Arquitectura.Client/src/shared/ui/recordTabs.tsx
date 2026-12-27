import { X } from 'lucide-react'

interface Props {
  label: string
  records: readonly string[]
  active: string | null
  recordLabel: (id: string) => string
  onOpen: (id: string) => void
  closeLabel?: (id: string) => string
  onClose?: (id: string) => void
}

/** Controlled quick-navigation links and optional close buttons, not a tab panel widget. */
export function RecordTabs({ label, records, active, recordLabel, onOpen, closeLabel, onClose }: Props) {
  const closable = Boolean(onClose && closeLabel)
  return records.length > 0 && <nav aria-label={label} className="flex min-w-0 flex-wrap gap-2">
    {records.map(id => <span key={id} className={`inline-flex min-w-0 max-w-full items-stretch rounded-lg border ${active === id
      ? 'border-primary bg-accent text-accent-foreground' : 'bg-card text-card-foreground'}`}>
      <button type="button" className={`min-h-11 min-w-0 break-words px-3 py-2 text-left text-sm hover:bg-accent hover:text-accent-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background sm:min-h-9 ${closable ? 'rounded-l-lg' : 'rounded-lg'} ${active === id ? 'font-semibold' : ''}`}
        aria-current={active === id ? 'page' : undefined} onClick={() => onOpen(id)}>{recordLabel(id)}</button>
      {onClose && closeLabel && <button type="button" className="flex min-h-11 min-w-11 shrink-0 items-center justify-center rounded-r-lg border-l px-2 hover:bg-accent hover:text-accent-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background sm:min-h-9 sm:min-w-9"
        aria-label={closeLabel(id)} onClick={() => onClose(id)}><X aria-hidden className="size-4"/></button>}
    </span>)}
  </nav>
}
