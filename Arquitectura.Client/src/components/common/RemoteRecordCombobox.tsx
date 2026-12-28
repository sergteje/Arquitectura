import { useState, type ComponentProps } from 'react'
import { Button } from '@/components/ui/button'
import { RecordComboboxField, type RecordOption } from '@/components/ui/record-combobox'
import type { FieldProps } from '@/components/ui/fields'
import { t } from '@/lib/uiText'
import { RemoteLookupLease, type LookupRequest, type LookupPage } from './RemoteRecordLookup'

type RemoteComboboxProps = FieldProps & {
  sourceKey: string
  scopeKey: string
  loadPage: (request: LookupRequest) => Promise<LookupPage<RecordOption>>
  multiple?: boolean
  disabled?: boolean
  readOnly?: boolean
  required?: boolean
  name?: string
}

/** Selection lives in the keyed, authenticated source lease. A change of session,
 * scope or source discards selected records and aborts obsolete query requests.
 * Named values integrate with native forms; no cache of entire catalogues. */
export function RemoteRecordCombobox(props: RemoteComboboxProps) {
  const {sourceKey,scopeKey,loadPage,...field} = props
  return <RemoteLookupLease sourceKey={sourceKey} scopeKey={scopeKey} loadPage={loadPage} getId={recordId}
    active={!field.disabled&&!field.readOnly}>{(state,isCurrent) => <ScopedRecordCombobox {...field} state={state} isCurrent={isCurrent}/>}</RemoteLookupLease>
}

const recordId = (item: RecordOption) => item.id
type LeaseState = Parameters<ComponentProps<typeof RemoteLookupLease<RecordOption>>['children']>[0]
function ScopedRecordCombobox({state,isCurrent,...field}: Omit<RemoteComboboxProps,'sourceKey'|'scopeKey'|'loadPage'> & {state:LeaseState;isCurrent:()=>boolean}) {
  const [selected, setSelected] = useState<RecordOption[]>([])
  const active = !field.disabled && !field.readOnly
  const { text, updateText, page, setPage, pending, items, query } = state
  // Base UI needs the selected labels even when the current server window has
  // moved on. Keep only the selected records and one current page.
  const known = [...new Map([...selected, ...items].map(item => [item.id, item])).values()]
  return <RecordComboboxField {...field} value={selected} onValueChange={next => {
    if (active && isCurrent()) setSelected(next)
  }} items={known} filteredItems={items} search={text} onSearchChange={updateText}
    pending={pending} failed={active && query.isError}
    footer={active && <div className="space-y-2">
      <div role="status" aria-live="polite" className="text-sm text-muted-foreground">
        {pending ? t('lookup.loading') : query.isError ? null : items.length === 0 ? t('lookup.empty') : null}
      </div>
      {query.isError && !pending && <div role="alert" className="flex flex-wrap items-center gap-2 text-sm text-destructive">
        <span>{t('lookup.failed')}</span><Button type="button" variant="outline" size="sm" onClick={()=>void query.refetch()}>{t('common.retry')}</Button>
      </div>}
      <nav aria-label={t('grid.pagination')} className="flex flex-wrap items-center justify-between gap-2">
        <Button type="button" variant="outline" disabled={pending || page === 1} onClick={()=>setPage(current=>current-1)}>{t('grid.previous')}</Button>
        <span aria-live="polite">{t('lookup.page',{page})}</span>
        <Button type="button" variant="outline" disabled={pending || query.isError || !query.data?.hasNextPage} onClick={()=>setPage(current=>current+1)}>{t('grid.next')}</Button>
      </nav>
    </div>}/>
}
