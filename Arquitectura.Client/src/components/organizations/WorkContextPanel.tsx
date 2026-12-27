import { useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
import { t, useUiLocale } from '@/lib/uiText'
import { organizationQueryFilters, runInOrganization, useOrganizationQuery, useOrganizationScope, useScopedOperation } from './organizationScope'
import { readWorkContext, mutateWorkContext } from './workContext/workContextApi'
import { emptySelection, parseWorkContextSelection, type Selection, type WorkContextMutation } from './workContext/workContextModel'
import { WorkContextSelection } from './workContext/WorkContextSelection'
import { WorkContextAssignments } from './workContext/WorkContextAssignments'
import { WorkContextAdministration } from './workContext/WorkContextAdministration'

function ContextEditor() {
  useUiLocale()
  const scope = useOrganizationScope()
  const client = useQueryClient()
  const operation = useScopedOperation(scope)
  const storageKey = 'work-context:' + JSON.stringify([scope.sessionEpoch, scope.userId, scope.organizationId])
  const [selected, setSelected] = useState<Selection>(() => {
    try { return parseWorkContextSelection(JSON.parse(sessionStorage.getItem(storageKey) ?? 'null')) }
    catch { return emptySelection }
  })
  const [message, setMessage] = useState<'work.saved' | 'work.failed' | null>(null)
  const query = useOrganizationQuery(['work-context'], readWorkContext, { refetchOnMount: 'always' })
  const data = query.isFetchedAfterMount && !query.isError && query.data?.ok ? query.data.value : null
  const pending = operation.pending || query.isFetching
  const admin = scope.permissions.includes('organizations.roles.manage')
  const writer = ['requests.read', 'requests.write'].every(code => scope.permissions.includes(code))

  function change(selection: Selection) {
    setSelected(selection)
    try { sessionStorage.setItem(storageKey, JSON.stringify(selection)) } catch { /* optional preference */ }
  }

  async function mutate(action: WorkContextMutation) {
    if (!data || query.isFetching) return
    const signal = operation.start()
    if (!signal) return
    setMessage(null)
    const filters = organizationQueryFilters(scope, ['work-context'])
    try {
      void client.invalidateQueries({ ...filters, refetchType: 'none' })
      const result = await runInOrganization(scope, combined => mutateWorkContext(scope, combined, action), signal)
      if (operation.current(signal)) setMessage(result.ok ? 'work.saved' : 'work.failed')
    } catch {
      if (operation.current(signal)) setMessage('work.failed')
    } finally {
      try {
        // Even a canceled POST may have committed; refresh the exact lease after settlement.
        if (scope.isCurrent()) await client.invalidateQueries(filters)
      } catch {
        if (operation.current(signal)) setMessage('work.failed')
      } finally { operation.finish(signal) }
    }
  }

  return <section className="space-y-3">
    {data ? <WorkContextSelection data={data} selected={selected} onChange={change} /> : <div>
      <p role={query.isFetching || query.isPending ? 'status' : 'alert'}>{t(query.isFetching || query.isPending ? 'organization.loading' : 'work.failed')}</p>
      <Button onClick={() => void query.refetch()} disabled={query.isFetching}>{t('organization.refresh')}</Button>
    </div>}
    {/* Keep draft/admin controls' local state over locale-key refetches, without displaying stale server data. */}
    <WorkContextAssignments data={data} selected={selected} writable={writer} pending={pending} mutate={mutate} />
    {admin && <WorkContextAdministration data={data} pending={pending} mutate={mutate} />}
    {data && <Button variant="outline" onClick={() => void query.refetch()} disabled={query.isFetching}>{t('organization.refresh')}</Button>}
    {data && message && <p role={message === 'work.failed' ? 'alert' : 'status'}>{t(message)}</p>}
  </section>
}

export function WorkContextPanel({ defaultOpen = false }: { defaultOpen?: boolean } = {}) {
  useUiLocale()
  const [open, setOpen] = useState(defaultOpen)
  return <div className="space-y-3 border rounded p-3">
    <Button variant="outline" onClick={() => setOpen(!open)} aria-expanded={open}>{t('work.title')}</Button>
    {open && <ContextEditor />}
  </div>
}
