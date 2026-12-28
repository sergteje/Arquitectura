import { useState } from 'react'
import { RecordComboboxField, type RecordOption, type RecordOptionGroup } from '@/components/ui/record-combobox'
import { RemoteRecordCombobox } from '@/components/common/RemoteRecordCombobox'
import type { LookupRequest } from '@/components/common/RemoteRecordLookup'
import { Checkbox } from '@/components/ui/checkbox'
import { Button } from '@/components/ui/button'
import { t, useUiLocale } from '@/lib/uiText'

const ids = ['9007199254740993','9007199254740995','9007199254740997','9007199254740999','9007199254741001','9007199254741003']
function fixture() {
  return [
    {id:ids[0],label:t('suite.selectMaterialA'),code:'MAT-01'},
    {id:ids[1],label:t('suite.selectMaterialB'),code:'MAT-02'},
    {id:ids[2],label:t('suite.selectServiceA'),code:'SER-01'},
    {id:ids[3],label:t('suite.selectServiceB'),code:'SER-02'},
    {id:ids[4],label:t('suite.selectMaterialC'),code:'MAT-03'},
    {id:ids[5],label:t('suite.selectServiceC'),code:'SER-03',disabled:true},
  ] satisfies RecordOption[]
}

export function SelectionExamples() {
  const locale = useUiLocale()
  const records = fixture()
  const groups: RecordOptionGroup[] = [
    {label:t('suite.optionA'),items:[records[0],records[1],records[4]]},
    {label:t('suite.optionB'),items:[records[2],records[3],records[5]]},
  ]
  const [single,setSingle] = useState<RecordOption[]>([])
  const [multiple,setMultiple] = useState<RecordOption[]>([])
  const [disabled,setDisabled] = useState(false)
  const [readOnly,setReadOnly] = useState(false)
  const [validate,setValidate] = useState(false)
  const [scope,setScope] = useState('A')
  const [fail,setFail] = useState(false)
  const [last,setLast] = useState<string[]>([])

  async function loadPage({search,page,signal}:LookupRequest) {
    // Deliberate local latency exposes loading, cancellation and retry states; no network.
    await new Promise<void>((resolve,reject) => {
      if(signal.aborted){reject(signal.reason);return}
      const timer=setTimeout(()=>{signal.removeEventListener('abort',cancel);resolve()},350)
      function cancel(){clearTimeout(timer);reject(signal.reason)}
      signal.addEventListener('abort',cancel,{once:true})
    })
    signal.throwIfAborted()
    if(fail) throw new Error(t('lookup.failed'))
    const remoteRecords = records.map(item => ({...item,label:'DEMO-'+item.code}))
    const recordsForScope = scope==='A' ? remoteRecords.slice(0,4) : remoteRecords.slice(4)
    const result = recordsForScope.filter(item => [item.id,item.label,item.code].join(' ').toLocaleLowerCase(locale).includes(search.toLocaleLowerCase(locale)))
    return {items:result.slice((page-1)*2,page*2),hasNextPage:result.length>page*2}
  }

  return <>
    <div className="space-y-3 rounded-lg border p-3">
      <div className="flex flex-wrap gap-3">
        <label className="flex items-center gap-2 text-sm"><Checkbox checked={disabled} onCheckedChange={setDisabled}/>{t('suite.disabled')}</label>
        <label className="flex items-center gap-2 text-sm"><Checkbox checked={readOnly} onCheckedChange={setReadOnly}/>{t('suite.locked')}</label>
      </div>
      <RecordComboboxField label={t('suite.selectSingle')} groups={groups} value={single.map(item=>records.find(record=>record.id===item.id)??item)} onValueChange={setSingle}
        disabled={disabled} readOnly={readOnly} required error={validate&&single.length===0?t('suite.selectRequired'):undefined}/>
      <RecordComboboxField label={t('suite.selectMultiple')} groups={groups} value={multiple.map(item=>records.find(record=>record.id===item.id)??item)} onValueChange={setMultiple}
        disabled={disabled} readOnly={readOnly} multiple/>
      <Button type="button" variant="outline" onClick={()=>setValidate(true)}>{t('suite.submit')}</Button>
    </div>
    <form className="space-y-3 rounded-lg border p-3" onSubmit={event=>{
      event.preventDefault();setLast(new FormData(event.currentTarget).getAll('selected').map(String))
    }}>
      <div className="flex flex-wrap gap-2">
        <Button type="button" variant="outline" onClick={()=>{setScope(value=>value==='A'?'B':'A');setLast([])}}>{t('suite.changeLookupScope',{scope})}</Button>
        <label className="flex items-center gap-2 text-sm"><Checkbox checked={fail} onCheckedChange={setFail}/>{t('suite.lookupFail')}</label>
      </div>
      <RemoteRecordCombobox label={t('suite.selectRemote')} sourceKey="suite-record-combobox" scopeKey={scope}
        name="selected" multiple loadPage={loadPage}/>
      <Button type="submit" variant="outline">{t('suite.submit')}</Button>
      <p role="status" className="break-all font-mono text-xs">{last.join(', ')}</p>
    </form>
  </>
}
