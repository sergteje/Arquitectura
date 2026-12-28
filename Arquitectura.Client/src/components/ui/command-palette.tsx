import { useEffect, useId, useRef, useState, type KeyboardEvent } from 'react'
import { Search, ArrowRight } from 'lucide-react'
import { Button } from './button'
import { Input } from './input'
import { Kbd } from './kbd'
import { Dialog, DialogTrigger, DialogContent, DialogHeader, DialogTitle, DialogDescription } from './dialog'
import { t, translate, useUiLocale, type UiTextKey } from '@/lib/uiText'

export interface CommandEntry {
  id: string
  labelKey: UiTextKey
  groupKey: UiTextKey
}

const normalize = (value: string) => value.normalize('NFD').replace(/\p{Diacritic}/gu, '').toLowerCase().trim()

/** Search only the caller's already-authorized in-memory entries, never remote records. */
export function CommandPalette({ entries, onChoose, shortcut, demo = false }: {
  entries: readonly CommandEntry[]
  onChoose: (id: string) => void
  shortcut?: 'primary' | 'alternate'
  demo?: boolean
}) {
  useUiLocale()
  const [open, setOpen] = useState(false)
  const [query, setQuery] = useState('')
  const searchId = useId()
  const inputRef = useRef<HTMLInputElement>(null)
  const resultsRef = useRef<HTMLDivElement>(null)
  const origin = useRef<HTMLElement | null>(null)
  const choosing = useRef(false)
  const filtered = entries.filter(entry => {
    const terms = normalize([entry.id, ...(['es-ES', 'en-US'] as const).flatMap(locale =>
      [translate(locale, entry.labelKey), translate(locale, entry.groupKey)])].join(' '))
    return normalize(query).split(/\s+/).every(word => terms.includes(word))
  })
  const groups = [...new Set(filtered.map(item => item.groupKey))]
  function changeOpen(next: boolean) {
    if (next) { setQuery(''); choosing.current = false; origin.current = null }
    setOpen(next)
  }
  useEffect(() => {
    if (!shortcut) return
    function onKey(event: globalThis.KeyboardEvent) {
      if (event.defaultPrevented || event.isComposing || event.repeat || event.altKey || event.shiftKey !== (shortcut === 'alternate') ||
        !(event.ctrlKey || event.metaKey) || event.key.toLowerCase() !== 'k') return
      // Do not open a second modal over a pending confirmation or editor.
      if (document.querySelector('[role="dialog"][data-state="open"],[role="alertdialog"][data-state="open"]')) return
      event.preventDefault()
      origin.current = document.activeElement instanceof HTMLElement ? document.activeElement : null
      choosing.current = false
      setQuery('')
      setOpen(true)
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [shortcut])
  function choose(id: string) {
    if (!entries.some(entry => entry.id === id)) return
    choosing.current = true
    setOpen(false)
    onChoose(id)
  }
  function move(event: KeyboardEvent, fromInput = false) {
    if (event.nativeEvent.isComposing) return
    const buttons = Array.from(resultsRef.current?.querySelectorAll<HTMLButtonElement>('button[data-command]') ?? [])
    if (!buttons.length) return
    if (fromInput && event.key === 'Enter') { event.preventDefault(); buttons[0].click(); return }
    if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp') return
    event.preventDefault()
    const index = buttons.findIndex(button => button === document.activeElement)
    const next = event.key === 'ArrowDown' ? index + 1 : (index < 0 ? buttons.length - 1 : index - 1)
    if (next < 0 || next >= buttons.length) inputRef.current?.focus()
    else buttons[next].focus()
  }
  const label = t(demo ? 'suite.productivity.open' : 'command.open')
  return <Dialog open={open} onOpenChange={changeOpen}>
    <DialogTrigger asChild>
      <Button type="button" variant="outline" aria-keyshortcuts={shortcut === 'alternate' ? 'Control+Shift+K Meta+Shift+K' : shortcut ? 'Control+K Meta+K' : undefined}
        className="min-h-11 w-full justify-start gap-2 sm:w-auto">
        <Search className="size-4 shrink-0" aria-hidden="true"/><span className="flex-1 text-left">{label}</span>
        {shortcut && <span className="hidden items-center gap-1 sm:flex" aria-hidden="true"><Kbd>Ctrl</Kbd><span>/</span><Kbd>⌘</Kbd>{shortcut === 'alternate' && <Kbd>Shift</Kbd>}<Kbd>K</Kbd></span>}
      </Button>
    </DialogTrigger>
    <DialogContent onOpenAutoFocus={event => { event.preventDefault(); inputRef.current?.focus() }}
      onCloseAutoFocus={event => {
        if (choosing.current && !demo) {
          if (document.querySelector('[role="alertdialog"][data-state="open"]')) event.preventDefault()
          return
        }
        if (origin.current?.isConnected) { event.preventDefault(); origin.current.focus() }
      }}>
      <DialogHeader>
        <DialogTitle>{t(demo ? 'suite.productivity.palette' : 'command.title')}</DialogTitle>
        <DialogDescription>{t(demo ? 'suite.productivity.localOnly' : 'command.description')}</DialogDescription>
      </DialogHeader>
      <label htmlFor={searchId} className="sr-only">{t('command.search')}</label>
      <Input id={searchId} ref={inputRef} value={query} onChange={event => setQuery(event.target.value)}
        placeholder={t('command.search')} onKeyDown={event => move(event, true)}/>
      <div role="status" className="text-xs text-muted-foreground">{t('command.count', { count: filtered.length })}</div>
      <div ref={resultsRef} className="max-h-[45dvh] space-y-3 overflow-y-auto" onKeyDown={event => move(event)}>
        {!filtered.length && <p className="rounded-md border border-dashed p-3 text-sm text-muted-foreground">{t('command.empty')}</p>}
        {groups.map(group => <section key={group} aria-label={t(group)} className="space-y-1">
          <h3 className="px-2 text-xs font-semibold uppercase tracking-wide text-muted-foreground">{t(group)}</h3>
          {filtered.filter(entry => entry.groupKey === group).map(entry => <Button key={entry.id} data-command type="button"
            variant="ghost" className="min-h-11 h-auto w-full justify-between gap-2 whitespace-normal text-left"
            onClick={() => choose(entry.id)}><span>{t(entry.labelKey)}</span><ArrowRight className="size-4 shrink-0" aria-hidden="true"/></Button>)}
        </section>)}
      </div>
      <p className="flex flex-wrap items-center gap-1 text-xs text-muted-foreground"><Kbd>↑</Kbd><Kbd>↓</Kbd> {t('command.move')} <Kbd>Enter</Kbd> {t('command.choose')} <Kbd>Esc</Kbd> {t('command.close')}</p>
    </DialogContent>
  </Dialog>
}
