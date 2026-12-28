import { useUiLocale, t } from '@/lib/uiText'
import { useId, useRef, useState, type KeyboardEvent, type ReactNode } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { useDebouncedValue } from '@/components/data-grid/utils/debounce'
import { assertCurrentSession, isCurrentSession, useAuthStore } from '@/stores/authStore'

export interface LookupRequest {
  search: string
  page: number
  signal: AbortSignal
}

export interface LookupPage<T> {
  items: T[]
  hasNextPage: boolean
}

export interface RemoteRecordLookupProps<T> {
  /** Stable identity of the provider and its filters. */
  sourceKey: string
  /** Server-authorized context identity; use an explicit value for a global source. */
  scopeKey: string
  loadPage: (request: LookupRequest) => Promise<LookupPage<T>>
  getId: (item: T) => string
  getLabel: (item: T) => string
  onSelect: (item: T) => void
}

function useRemoteLookupPage<T>({
  sourceKey, scopeKey, loadPage, getId, epoch, active = true,
}: Omit<RemoteRecordLookupProps<T>, 'getLabel' | 'onSelect'> & { epoch: number; active?: boolean }) {
  const locale = useUiLocale()
  const [text, setText] = useState('')
  const [page, setPage] = useState(1)
  const search = text.trim()
  const debouncedSearch = useDebouncedValue(search, 250)
  const debouncing = search !== debouncedSearch
  const query = useQuery({
    // Change the key immediately on typing, rather than keep old results selectable
    // while the debounce timer or an out-of-order network response is pending.
    queryKey: ['recordLookup', epoch, scopeKey, sourceKey, locale, search, page],
    enabled: active && !debouncing,
    placeholderData: undefined,
    retry: false,
    staleTime: 0,
    queryFn: async ({ signal }) => {
      assertCurrentSession(epoch)
      signal.throwIfAborted()
      const result = await loadPage({ search, page, signal })
      assertCurrentSession(epoch)
      signal.throwIfAborted()
      const ids = result.items.map(getId)
      if (ids.some(id => !id.trim()) || new Set(ids).size !== ids.length) {
        throw new Error(t('lookup.invalidRecords'))
      }
      return result
    },
  })

  const pending = active && (debouncing || query.isPending || query.isFetching)
  const items = active && !pending && !query.isError ? query.data?.items ?? [] : []

  function updateText(value: string) {
    if (value.trim() !== search) setPage(1)
    setText(value)
  }
  return { text, updateText, page, setPage, pending, items, query }
}

type LookupLeaseProps<T> = Omit<RemoteRecordLookupProps<T>, 'getLabel' | 'onSelect'> & {
  active?: boolean
  children: (state: ReturnType<typeof useRemoteLookupPage<T>>, isCurrent: () => boolean) => ReactNode
}

/** A single authenticated query lease shared by the existing navigation lookup
 * and form combobox. Remount all presentation state when scope/source/session changes. */
export function RemoteLookupLease<T>(props: LookupLeaseProps<T>) {
  const epoch = useAuthStore(state => state.sessionEpoch)
  const authenticated = useAuthStore(state => state.isAuthenticated)
  if (!authenticated || !props.scopeKey.trim() || !props.sourceKey.trim()) return null
  return <ScopedLookupLease key={JSON.stringify([epoch, props.scopeKey, props.sourceKey])} {...props} epoch={epoch}/>
}
function ScopedLookupLease<T>({children, ...props}: LookupLeaseProps<T> & {epoch: number}) {
  const state = useRemoteLookupPage(props)
  return children(state, () => isCurrentSession(props.epoch))
}

export function RemoteRecordLookup<T>({getLabel,onSelect,...source}: RemoteRecordLookupProps<T>) {
  return <RemoteLookupLease {...source}>{(state,isCurrent) =>
    <LookupPresentation state={state} getId={source.getId} getLabel={getLabel} onSelect={onSelect} isCurrent={isCurrent}/>
  }</RemoteLookupLease>
}

function LookupPresentation<T>({state,getId,getLabel,onSelect,isCurrent}: Pick<RemoteRecordLookupProps<T>, 'getId' | 'getLabel' | 'onSelect'> & {
  state: ReturnType<typeof useRemoteLookupPage<T>>; isCurrent: () => boolean
}) {
  const inputId = useId()
  const inputRef = useRef<HTMLInputElement>(null)
  const listRef = useRef<HTMLUListElement>(null)
  const { text, updateText, page, setPage, pending, items, query } = state

  function focusResult(event: KeyboardEvent, index: number) {
    if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp') return
    const buttons = listRef.current?.querySelectorAll<HTMLButtonElement>('button')
    if (!buttons?.length) return
    event.preventDefault()
    if (event.key === 'ArrowUp' && index === 0) inputRef.current?.focus()
    else buttons[Math.min(buttons.length - 1, Math.max(0, index + (event.key === 'ArrowDown' ? 1 : -1)))].focus()
  }

  return (
    <div className="space-y-3">
      <label htmlFor={inputId} className="text-sm font-medium">{t('lookup.search')}</label>
      <Input
        ref={inputRef}
        id={inputId}
        type="search"
        value={text}
        onChange={event => updateText(event.target.value)}
        onKeyDown={event => {
          if (event.key === 'ArrowDown') focusResult(event, -1)
        }}
      />
      <div role="status" aria-live="polite">
        {pending ? t('lookup.loading') : !query.isError && items.length === 0 ? t('lookup.empty') : null}
      </div>
      {!pending && query.isError && (
        <div role="alert" className="space-y-2">
          <p>{t('lookup.failed')}</p>
          <Button type="button" variant="outline" onClick={() => void query.refetch()}>{t('common.retry')}</Button>
        </div>
      )}
      <ul ref={listRef} aria-label={t('lookup.results')} className="max-h-64 space-y-1 overflow-y-auto">
        {items.map((item, index) => (
          <li key={getId(item)}>
            <Button
              type="button"
              variant="outline"
              className="h-auto w-full justify-start whitespace-normal text-left"
              onKeyDown={event => focusResult(event, index)}
              onClick={() => {
                if (isCurrent()) onSelect(item)
              }}
            >{getLabel(item)}</Button>
          </li>
        ))}
      </ul>
      <nav aria-label={t('grid.pagination')} className="flex items-center justify-between gap-2">
        <Button type="button" variant="outline" disabled={pending || page === 1}
          onClick={() => setPage(current => current - 1)}>{t('grid.previous')}</Button>
        <span aria-live="polite">{t('lookup.page', { page })}</span>
        <Button type="button" variant="outline" disabled={pending || query.isError || !query.data?.hasNextPage}
          onClick={() => setPage(current => current + 1)}>{t('grid.next')}</Button>
      </nav>
    </div>
  )
}
