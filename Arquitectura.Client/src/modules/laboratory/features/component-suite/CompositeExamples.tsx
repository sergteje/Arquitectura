import { useState } from 'react'
import { PageHeader } from '@/components/common/PageHeader'
import { RemoteRecordLookup } from '@/components/common/RemoteRecordLookup'
import { TextField } from '@/components/ui/fields'
import { FormActions } from '@/shared/ui/formActions'
import { RecordTabs } from '@/shared/ui/recordTabs'
import { HistoryPager } from '@/shared/components/HistoryPager'
import { t, useUiLocale } from '@/lib/uiText'
import { useTheme } from '@/lib/theme'

const records = ['9007199254740993', '9007199254740995', '9007199254740997']
const recordLabel = (id: string) => t('workspace.recordTab', { id })

export function CompositeExamples() {
  useUiLocale()
  const { resolvedTheme } = useTheme()
  const [documents, setDocuments] = useState(records.slice(0, 2))
  const [active, setActive] = useState<string | null>(records[0])
  const [pending, setPending] = useState(false)
  const [readonly, setReadonly] = useState(false)
  const [submitted, setSubmitted] = useState(false)
  const [value, setValue] = useState('DEMO')
  const [page, setPage] = useState(1)

  function open(id: string) {
    setDocuments(items => items.includes(id) ? items : [...items, id])
    setActive(id)
  }
  function close(id: string) {
    setDocuments(items => items.filter(item => item !== id))
    if (active === id) setActive(null)
  }

  return <>
    <PageHeader title={t('suite.compositeHeading')} description={t('suite.compositeDescription')}
      actionLabel={t('suite.addRecord')} onAction={() => open(records[2])} isDark={resolvedTheme === 'dark'}/>
    <div className="space-y-2 rounded-lg border p-3">
      <RecordTabs label={t('workspace.recordTabs')} records={documents} active={active} recordLabel={recordLabel}
        onOpen={open} closeLabel={id => t('workspace.closeRecord', { id })} onClose={close}/>
      <p role="status" className="break-all text-sm text-muted-foreground">{active ? recordLabel(active) : t('suite.noAction')}</p>
    </div>
    <div className="rounded-lg border p-3">
      <RemoteRecordLookup sourceKey="suite-composite-records" scopeKey="suite-local" getId={id => id} getLabel={recordLabel}
        loadPage={async ({ search, page, signal }) => {
          signal.throwIfAborted()
          const items = records.filter(id => recordLabel(id).toLocaleLowerCase().includes(search.toLocaleLowerCase()))
          return { items: items.slice((page - 1) * 2, page * 2), hasNextPage: items.length > page * 2 }
        }} onSelect={open}/>
    </div>
    <form className="min-w-0 space-y-3 rounded-lg border p-3" onSubmit={event => {
      event.preventDefault()
      if (!readonly && !pending) setSubmitted(true)
    }}>
      <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={pending} onChange={event => setPending(event.target.checked)}/>{t('suite.pendingToggle')}</label>
      <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={readonly} onChange={event => setReadonly(event.target.checked)}/>{t('suite.locked')}</label>
      <TextField name="example" label={t('suite.compositeValue')} value={value} onChange={event => setValue(event.target.value)} readOnly={readonly} disabled={pending}/>
      <FormActions secondaryLabel={t('suite.reset')} onSecondary={() => {setSubmitted(false);setPending(false);setReadonly(false);setValue('DEMO')}}
        secondaryDisabled={pending} primary={readonly ? undefined : {label:t('suite.submit'),pending}}/>
      {submitted && <p role="status" className="text-sm text-success">{t('suite.valid')}</p>}
    </form>
    <HistoryPager label={t('suite.historyPager')} page={page} totalCount={5} pageSize={2} maxPage={3} onPageChange={setPage}/>
  </>
}
