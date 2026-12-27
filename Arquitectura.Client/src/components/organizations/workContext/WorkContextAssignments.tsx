import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { SelectField } from '@/components/ui/fields'
import { t, useUiLocale } from '@/lib/uiText'
import { selectionOptions, type Selection, type WorkContext, type WorkContextMutation } from './workContextModel'

export function WorkContextAssignments({ data, selected, writable, pending, mutate }: {
  data: WorkContext | null; selected: Selection; writable: boolean; pending: boolean
  mutate: (action: WorkContextMutation) => Promise<void>
}) {
  useUiLocale()
  const [draftId, setDraftId] = useState('')
  if (!data) return null
  const draft = data.drafts.find(item => item.requestId === draftId)
  const { valid } = selectionOptions(data, selected)

  return <>
    {writable && <div className="grid min-w-0 gap-3 rounded-lg border bg-card p-4 sm:grid-cols-[minmax(0,1fr)_auto] sm:items-end">
      <SelectField fieldClassName="min-w-0" className="max-sm:min-h-11" label={t('work.draft')} value={draftId} onChange={event => setDraftId(event.target.value)}>
        <option value="">{t('work.select')}</option>
        {data.drafts.map(item => <option key={item.requestId} value={item.requestId}>{item.subject}</option>)}
      </SelectField>
      <Button type="button" className="h-auto whitespace-normal max-sm:min-h-11" disabled={!valid || !draft || pending} onClick={() => {
        if (valid && draft) void mutate({ action: 'assign', ...selected, requestId: draft.requestId, expectedVersion: draft.version })
      }}>{t('work.assign')}</Button>
    </div>}
    {data.assignments.length > 0 && <ul className="min-w-0 divide-y rounded-lg border bg-card p-4 text-sm">{data.assignments.map(item => (
      <li key={item.requestId} className="break-words py-2 first:pt-0 last:pb-0">
        {t('work.assigned')} #{item.requestId} · {data.branches.find(branch => branch.branchId === item.branchId)?.name}
        {' / '}{data.centers.find(center => center.workCenterId === item.workCenterId)?.name} · {item.documentDate}
        {data.periods.find(period => period.periodId === item.periodId)?.isClosed
          && <span className="font-medium text-warning"> · {t('work.assignmentClosed')}</span>}
      </li>
    ))}</ul>}
  </>
}
