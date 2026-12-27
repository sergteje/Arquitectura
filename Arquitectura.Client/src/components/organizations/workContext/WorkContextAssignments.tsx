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
    {writable && <div className="flex gap-2 flex-wrap items-end">
      <SelectField label={t('work.draft')} value={draftId} onChange={event => setDraftId(event.target.value)}>
        <option value="">{t('work.select')}</option>
        {data.drafts.map(item => <option key={item.requestId} value={item.requestId}>{item.subject}</option>)}
      </SelectField>
      <Button disabled={!valid || !draft || pending} onClick={() => {
        if (valid && draft) void mutate({ action: 'assign', ...selected, requestId: draft.requestId, expectedVersion: draft.version })
      }}>{t('work.assign')}</Button>
    </div>}
    {data.assignments.length > 0 && <ul className="text-sm">{data.assignments.map(item => (
      <li key={item.requestId}>
        {t('work.assigned')} #{item.requestId} · {data.branches.find(branch => branch.branchId === item.branchId)?.name}
        {' / '}{data.centers.find(center => center.workCenterId === item.workCenterId)?.name} · {item.documentDate}
        {data.periods.find(period => period.periodId === item.periodId)?.isClosed
          && <span className="text-amber-700 dark:text-amber-300"> · {t('work.assignmentClosed')}</span>}
      </li>
    ))}</ul>}
  </>
}
