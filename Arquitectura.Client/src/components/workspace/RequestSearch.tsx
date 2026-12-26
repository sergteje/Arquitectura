import { useEffect, useRef, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { DataTableRestAdapter } from '@/components/data-grid/adapters/rest/dataTableRestAdapter'
import { organizationQueryKey, useOrganizationScope } from '@/components/organizations/organizationScope'
import { parseSearchHits } from './searchHits'
import { t, useUiLocale } from '@/lib/uiText'

export function RequestSearch({ onOpen }: { onOpen:(id:string)=>void }) {
  const scope = useOrganizationScope()
  const locale = useUiLocale()
  const [input,setInput] = useState('')
  const [search,setSearch] = useState('')
  const field = useRef<HTMLInputElement>(null)
  useEffect(() => {
    const shortcut = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k' && !document.querySelector('[role="dialog"]')) {
        event.preventDefault(); field.current?.focus()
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
  return <div className="rounded-lg border bg-card p-3 space-y-2">
    <form className="flex flex-wrap gap-2 items-end" onSubmit={event => {event.preventDefault(); if(scope.isCurrent())setSearch(input.trim())}}>
      <div className="grow">
        <label className="block text-sm font-medium" htmlFor="workspace-search">{t('workspace.search')}</label>
        <input ref={field} id="workspace-search" aria-keyshortcuts="Control+K Meta+K" maxLength={100} value={input} onChange={event => setInput(event.target.value)} className="w-full border px-3 py-2 rounded bg-background" placeholder={t('workspace.searchHint')}/>
      </div>
      <button type="submit" className="rounded bg-primary text-primary-foreground px-3 py-2 text-sm" disabled={input.trim().length<2}>{t('workspace.searchButton')}</button>
      <button type="button" className="rounded border px-3 py-2 text-sm" onClick={()=>{setInput('');setSearch('')}}>{t('workspace.clear')}</button>
    </form>
    {search === input.trim() && query.isFetching && <p role="status">{t('workspace.searching')}</p>}
    {search === input.trim() && query.isError && <p role="alert">{t('workspace.searchFailed')}</p>}
    {results && (results.length ? <ul aria-label={t('workspace.results')} className="space-y-1">{results.map(hit=><li key={hit.id}><button className="block text-left rounded w-full hover:bg-muted px-2 py-1" type="button" onClick={()=>{if(scope.isCurrent())onOpen(hit.id)}}>{hit.subject} · #{hit.id}</button></li>)}</ul> : <p role="status">{t('workspace.noResults')}</p>)}
  </div>
}
