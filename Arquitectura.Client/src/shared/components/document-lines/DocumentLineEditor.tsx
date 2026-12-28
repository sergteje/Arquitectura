import { useId, useRef, useState, type KeyboardEvent } from 'react'
import { Copy, Plus, Trash2 } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { DecimalField, SelectField, TextField, TextareaField } from '@/components/ui/fields'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { AlertDialog, AlertDialogAction, AlertDialogCancel, AlertDialogContent, AlertDialogDescription, AlertDialogFooter, AlertDialogHeader, AlertDialogTitle } from '@/components/ui/alert-dialog'
import { InlineFeedback } from '@/shared/ui/operationalFeedback'
import { formatScaled } from '@/shared/utils/scaledDecimal'
import { t, useUiLocale, type UiTextKey } from '@/lib/uiText'
import { checkDocument, maxDocumentLines, parseDocumentTsv, type DocumentLine, type DocumentLineValues, type LineField } from './documentLineModel'

const fields = ['description', 'quantity', 'price', 'discount'] as const
const labels: Record<LineField, UiTextKey> = {
  description: 'suite.lines.description', quantity: 'suite.lines.quantity', price: 'suite.lines.price', discount: 'suite.lines.discount',
}
const errors: Record<LineField, UiTextKey> = {
  description: 'suite.lines.descriptionError', quantity: 'suite.lines.quantityError', price: 'suite.lines.priceError', discount: 'suite.lines.discountError',
}

interface Props {
  lines: readonly DocumentLine[]
  writable: boolean
  onLines: (lines: DocumentLine[]) => void
  createId: () => string
  articlePresets?: readonly string[]
}

export function DocumentLineEditor({ lines, writable, onLines, createId, articlePresets = [] }: Props) {
  const locale = useUiLocale()
  const prefix = useId()
  const { checks, invalidRows, overflow, minor } = checkDocument(lines)
  const [preset, setPreset] = useState('')
  const [removeId, setRemoveId] = useState<string | null>(null)
  const removeTrigger = useRef<HTMLButtonElement | null>(null)
  const [pasteOpen, setPasteOpen] = useState(false)
  const [paste, setPaste] = useState('')
  const [preview, setPreview] = useState<DocumentLineValues[] | null>(null)
  const [pasteError, setPasteError] = useState(false)
  const canAdd = writable && lines.length < maxDocumentLines
  const money = (value: bigint | null) => value === null ? '—' : formatScaled(value.toString(), 2, locale === 'es-ES' ? ',' : '.') + ' EUR'
  const id = (line: string, field: LineField) => prefix + '-' + line + '-' + field
  const focus = (line: string, field: LineField = 'description') => requestAnimationFrame(() => document.getElementById(id(line, field))?.focus())
  function update(next: DocumentLine[]) {
    if (!writable) return
    setPreview(null); setPasteError(false)
    onLines(next)
  }
  function change(lineId: string, field: LineField, value: string) {
    update(lines.map(line => line.id === lineId ? { ...line, [field]: value } : line))
  }
  function add(after?: number, values?: DocumentLineValues, field: LineField = 'description') {
    if (!canAdd) return
    const row = { description: preset, quantity: '1', price: '0,00', discount: '', ...values, id: createId() }
    const position = after === undefined ? lines.length : after + 1
    update([...lines.slice(0, position), row, ...lines.slice(position)])
    focus(row.id, field)
  }
  function duplicate(index: number) {
    const { description, quantity, price, discount } = lines[index]
    add(index, { description, quantity, price, discount })
  }
  function remove(lineId: string) {
    if (!writable || lines.length <= 1) return
    const index = lines.findIndex(line => line.id === lineId)
    if (index < 0) return
    const next = lines.filter(line => line.id !== lineId)
    update(next)
    focus(next[Math.min(index, next.length - 1)].id)
  }
  function keyboard(event: KeyboardEvent<HTMLInputElement>, index: number, field: LineField) {
    if (!writable || event.nativeEvent.isComposing || event.ctrlKey || event.metaKey) return
    const enter = event.key === 'Enter' && !event.altKey
    const vertical = event.altKey && !event.shiftKey && (event.key === 'ArrowUp' || event.key === 'ArrowDown')
    if (!enter && !vertical) return
    event.preventDefault()
    const next = index + (event.shiftKey || event.key === 'ArrowUp' ? -1 : 1)
    if (next === lines.length && enter) add(index, { description: '', quantity: '1', price: '0,00', discount: '' }, field)
    else if (next >= 0 && next < lines.length) focus(lines[next].id, field)
  }
  function preparePaste() {
    if (!writable) return
    const parsed = parseDocumentTsv(paste, maxDocumentLines - lines.length)
    const valid = parsed !== null && checkDocument([...lines, ...parsed]).minor !== null
    setPreview(valid ? parsed : null); setPasteError(!valid)
  }
  function applyPaste() {
    if (!writable || !preview) return
    const parsed = parseDocumentTsv(paste, maxDocumentLines - lines.length)
    if (!parsed || checkDocument([...lines, ...parsed]).minor === null) {
      setPreview(null); setPasteError(true); return
    }
    const additions = parsed.map(line => ({ ...line, id: createId() }))
    update([...lines, ...additions]); setPaste(''); setPasteOpen(false)
    focus(additions[0].id)
  }
  return <div className="min-w-0 space-y-3">
    <div className="flex flex-wrap items-end gap-2">
      {writable && <><SelectField label={t('suite.lines.article')} value={preset} onChange={event => setPreset(event.target.value)} fieldClassName="w-full sm:w-44">
        <option value="">{t('suite.lines.blank')}</option>{articlePresets.map(code => <option key={code}>{code}</option>)}
      </SelectField>
      <Button type="button" disabled={!canAdd} onClick={() => add()}><Plus className="mr-1 size-4" aria-hidden="true"/>{t('suite.lines.add')}</Button>
      <Button type="button" variant="outline" disabled={!canAdd} aria-expanded={pasteOpen} onClick={() => {setPasteOpen(!pasteOpen);setPreview(null);setPasteError(false)}}>{t('suite.lines.paste')}</Button></>}
      <span className="ml-auto text-sm text-muted-foreground" role="status">{t('suite.lines.count', { count: lines.length })}</span>
    </div>
    <p className="text-xs text-muted-foreground">{t('suite.lines.keyboard')}</p>
    <div role="region" aria-label={t('suite.lines.table')} className="min-w-0 overflow-hidden rounded-lg border [&>div]:max-h-[48dvh]">
      <Table className="min-w-[50rem]">
        <TableHeader className="sticky top-0 z-10 bg-card">
          <TableRow><TableHead scope="col" className="w-12">#</TableHead>
            {fields.map(field => <TableHead scope="col" key={field}>{t(labels[field])}</TableHead>)}
            <TableHead scope="col" className="text-right">{t('suite.lines.amount')}</TableHead>
            {writable && <TableHead scope="col" className="w-24">{t('suite.lines.actions')}</TableHead>}</TableRow>
        </TableHeader>
        <TableBody>{lines.map((line, index) => <TableRow key={line.id} data-line-id={line.id}>
          <TableHead scope="row" className="font-mono tabular-nums">{index + 1}</TableHead>
          {fields.map(field => {
            const error = checks[index].invalid.includes(field) ? t(errors[field]) : undefined
            const label = t('suite.lines.cell', { field: t(labels[field]), number: index + 1 })
            const common = { id: id(line.id,field), label, labelClassName: 'sr-only', fieldClassName: 'min-w-0',
              className: 'max-sm:min-h-11 ' + (field === 'description' ? 'w-44' : 'w-24 text-right tabular-nums'),
              value: line[field], readOnly: !writable, error,
              onKeyDown: (event: KeyboardEvent<HTMLInputElement>) => keyboard(event,index,field) }
            return <TableCell key={field} className="align-top">
              {field === 'description' ? <TextField {...common} onChange={event => change(line.id,field,event.target.value)}/>
                : <DecimalField {...common} onValueChange={value => change(line.id,field,value)}/>}
            </TableCell>
          })}
          <TableCell className="whitespace-nowrap text-right align-top tabular-nums"><output aria-label={t('suite.lines.cell', { field: t('suite.lines.amount'), number: index + 1 })}>{money(checks[index].minor)}</output>
            {checks[index].overflow && <p className="text-xs text-destructive">{t('suite.lines.overflow')}</p>}</TableCell>
          {writable && <TableCell className="align-top"><div className="flex gap-1">
            <Button type="button" size="icon" variant="outline" className="max-sm:size-11" disabled={!canAdd} aria-label={t('suite.lines.duplicate', { number: index + 1 })} onClick={() => duplicate(index)}><Copy className="size-4" aria-hidden="true"/></Button>
            <Button type="button" size="icon" variant="outline" className="max-sm:size-11" disabled={lines.length <= 1} aria-label={t('suite.lines.remove', { number: index + 1 })} onClick={event => { if (line.description.trim()) { removeTrigger.current = event.currentTarget; setRemoveId(line.id) } else remove(line.id) }}><Trash2 className="size-4" aria-hidden="true"/></Button>
          </div></TableCell>}
        </TableRow>)}</TableBody>
      </Table>
    </div>
    <div className="flex flex-wrap justify-between gap-2 rounded-md bg-accent p-3 font-semibold text-accent-foreground">
      <span>{t('suite.lines.total')}</span><output aria-label={t('suite.lines.total')} aria-live="polite" className="break-all tabular-nums">{money(minor)}</output>
    </div>
    {invalidRows > 0 && <InlineFeedback tone="destructive" role="alert">{t('suite.lines.invalidRows', { count: invalidRows })}</InlineFeedback>}
    {overflow && <InlineFeedback tone="destructive" role="alert">{t('suite.lines.overflow')}</InlineFeedback>}
    {!canAdd && writable && <p className="text-xs text-muted-foreground">{t('suite.lines.max')}</p>}
    {pasteOpen && writable && <div className="space-y-2 rounded-md border bg-muted/40 p-3">
      <TextareaField label={t('suite.lines.pasteLabel')} hint={t('suite.lines.pasteHint')} value={paste} onChange={event => {setPaste(event.target.value);setPreview(null);setPasteError(false)}}/>
      <Button type="button" variant="outline" onClick={preparePaste}>{t('suite.lines.preview')}</Button>
      {pasteError && <InlineFeedback tone="destructive" role="alert">{t('suite.lines.pasteError')}</InlineFeedback>}
      {preview && <><ul className="max-h-28 overflow-auto rounded-md border bg-card p-2 text-sm">{preview.map((row,index) => <li key={index} className="break-words">{row.description} · {row.quantity} × {row.price} − {row.discount || '0'}%</li>)}</ul>
        <Button type="button" onClick={applyPaste}>{t('suite.lines.apply', { count: preview.length })}</Button></>}
    </div>}
    <AlertDialog open={removeId !== null} onOpenChange={open => {if (!open) setRemoveId(null)}}>
      <AlertDialogContent onCloseAutoFocus={event => { event.preventDefault(); if (removeTrigger.current?.isConnected) removeTrigger.current.focus() }}><AlertDialogHeader>
        <AlertDialogTitle>{t('suite.lines.removeTitle')}</AlertDialogTitle>
        <AlertDialogDescription>{t('suite.lines.removeDescription')}</AlertDialogDescription>
      </AlertDialogHeader><AlertDialogFooter><AlertDialogCancel>{t('common.cancel')}</AlertDialogCancel>
        <AlertDialogAction className="bg-destructive-action text-destructive-foreground hover:bg-destructive-hover" onClick={() => {if (removeId) remove(removeId);setRemoveId(null)}}>{t('suite.lines.removeConfirm')}</AlertDialogAction>
      </AlertDialogFooter></AlertDialogContent>
    </AlertDialog>
  </div>
}
