import { useEffect, useId, useRef, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { DataTableRestAdapter } from '@/components/data-grid/adapters/rest/dataTableRestAdapter'
import { organizationQueryKey, useOrganizationScope } from '@/components/organizations/organizationScope'
import { parseSearchHits } from './searchHits'
import { t, useUiLocale } from '@/lib/uiText'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Search } from 'lucide-react'

export function RequestSearch({ onOpen }: { onOpen:(id:string)=>void }) {
  const scope = useOrganizationScope()
  const locale = useUiLocale()
  const [input,setInput] = useState('')
  const [search,setSearch] = useState('')
  const field = useRef<HTMLInputElement>(null)
  const formId = useId()
  const [expanded,setExpanded] = useState(false)
  const focusRequested = useRef(false)
  useEffect(() => {
    if (expanded && focusRequested.current) { focusRequested.current = false; field.current?.focus() }
  },[expanded])
  useEffect(() => {
    const shortcut = (event: KeyboardEvent) => {
      if (!event.defaultPrevented && !event.isComposing && !event.repeat && !event.shiftKey && !event.altKey &&
          (event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k' && !document.querySelector('[role="dialog"],[role="alertdialog"]')) {
        event.preventDefault()
        if (field.current?.getClientRects().length) field.current.focus()
        else { focusRequested.current = true; setExpanded(true) }
      }
    }
    window.addEventListener('keydown',shortcut)
    return () => window.removeEventListener('keydown',shortcut)
  },[])
  const query = useQuery({
    queryKey: organizationQueryKey(scope,['workspace-search',search],locale),
    queryFn: async ({signal}) => {
      const adapter = new DataTableRestAdapter({ organizationScope: scope })
      const data = await adapter.getData('LabRequests',{ page:1,pageSize:10,search,sorting:[],filters:[] },{signal})
      return parseSearchHits(data?.items)
    },
    enabled: search.length >= 2 && scope.isCurrent(),
    staleTime: 0, retry:false, gcTime: 0,
  })
  const results = !query.isError && !query.isFetching && scope.isCurrent() && search === input.trim() ? query.data : undefined
  return <div className="rounded-lg border bg-card p-2 sm:p-3 space-y-2">
    <Button type="button" variant="outline" className="w-full min-h-11 justify-start sm:hidden" aria-expanded={expanded} aria-controls={formId} onClick={()=>setExpanded(value=>!value)}>
      <Search className="mr-2 size-4 shrink-0" aria-hidden="true"/>{t('workspace.search')}
      {!expanded && results && <span className="ml-auto rounded-md bg-muted px-2 py-1 text-xs tabular-nums">{results.length}</span>}
    </Button>
    <div id={formId} className={expanded ? 'space-y-2' : 'hidden sm:block sm:space-y-2'}>
    <form className="flex flex-wrap gap-2 items-end" onSubmit={event => {event.preventDefault(); if(scope.isCurrent())setSearch(input.trim())}}>
      <div className="min-w-0 grow sm:min-w-48">
        <label className="mb-1.5 block text-sm font-semibold" htmlFor="workspace-search">{t('workspace.search')}</label>
        <Input ref={field} id="workspace-search" aria-keyshortcuts="Control+K Meta+K" maxLength={100} className="max-sm:min-h-11" value={input} onChange={event => { setInput(event.target.value); setExpanded(true) }} placeholder={t('workspace.searchHint')}/>
      </div>
      <Button type="submit" className="max-sm:min-h-11" disabled={input.trim().length<2}><Search className="mr-2 size-4" aria-hidden="true"/>{t('workspace.searchButton')}</Button>
      <Button type="button" variant="outline" className="max-sm:min-h-11" onClick={()=>{setInput('');setSearch('')}}>{t('workspace.clear')}</Button>
    </form>
    {search === input.trim() && query.isFetching && <p role="status">{t('workspace.searching')}</p>}
    {search === input.trim() && query.isError && <p role="alert">{t('workspace.searchFailed')}</p>}
    {results && (results.length ? <ul aria-label={t('workspace.results')} className="space-y-1">{results.map(hit=><li key={hit.id}><button className="block min-h-9 w-full break-words rounded-md px-2 py-2 text-left text-sm hover:bg-muted focus-visible:outline-2 focus-visible:outline-ring" type="button" onClick={()=>{if(scope.isCurrent())onOpen(hit.id)}}>{hit.subject} · #{hit.id}</button></li>)}</ul> : <p role="status">{t('workspace.noResults')}</p>)}
    </div>
  </div>
}
