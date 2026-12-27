import {useId,useState} from 'react'
import {ChevronDown} from 'lucide-react'
import {Button} from '@/components/ui/button'
import {TextField,SelectField} from '@/components/ui/fields'
import {InlineFeedback,StatusBadge} from '@/shared/ui/operationalFeedback'
import {requestStateTone} from './requestStateTone'
import {useOrganizationScope,useScopedOperation} from '@/components/organizations/organizationScope'
import {t,useUiLocale} from '@/lib/uiText'
import {labRequestTraceApi,type Attachment,type LinkKind,type RequestTrace} from '@/services/labRequestTraceApi'
import {labRequestsApi,type LabRequest} from '@/services/labRequestsApi'
import {parsePositiveBigintText,type OrganizationFailure} from '@/services/organizationsApi'
import {problemMessage} from '@/lib/problem'
import {downloadBlob} from '@/shared/utils/downloadBlob'

/** Explicit expansion avoids fetching additional private records until requested. */
export function LabRequestTracePanel({record}:{record:LabRequest}){
  const locale=useUiLocale()
  const scope=useOrganizationScope()
  const contentId=useId()
  const [open,setOpen]=useState(false)
  const [focus,setFocus]=useState(record)
  const [trace,setTrace]=useState<RequestTrace|null>(null)
  const [otherId,setOtherId]=useState('')
  const [kind,setKind]=useState<LinkKind>('related')
  const [target,setTarget]=useState<LabRequest|null>(null)
  const [file,setFile]=useState<File|null>(null)
  const [failure,setFailure]=useState<OrganizationFailure['error']|'transport'|null>(null)
  const {start,current,finish,pending:busy}=useScopedOperation(scope)
  async function run(action:(signal:AbortSignal)=>Promise<void>){
    const signal=start();if(!signal)return
    setFailure(null)
    try{await action(signal)}catch{if(current(signal))setFailure('transport')}
    finally{finish(signal)}
  }
  async function load(id:string,signal:AbortSignal){
    const detail=await labRequestsApi.get(scope,id,signal)
    if(!current(signal))return
    if(!detail.ok){setFailure(detail.error);return}
    const result=await labRequestTraceApi.read(scope,id,signal)
    if(!current(signal))return
    if(!result.ok){setFailure(result.error);return}
    setFocus(detail.value);setTrace(result.value);setTarget(null);setOtherId('');setFile(null)
  }
  function show(){setOpen(true);void run(signal=>load(record.requestId,signal))}
  function lookup(){void run(async signal=>{
    const result=await labRequestsApi.get(scope,otherId,signal)
    if(!current(signal))return
    if(!result.ok){setFailure(result.error);return}setTarget(result.value)
  })}
  function link(){if(!target||!trace)return;void run(async signal=>{
    const result=await labRequestTraceApi.link(scope,focus.requestId,target.requestId,kind,trace.version,target.version,signal)
    if(!current(signal))return
    if(!result.ok){setFailure(result.error);return}setTrace(result.value);setTarget(null);setOtherId('')
  })}
  function attach(){if(!file||!trace)return;void run(async signal=>{
    const result=await labRequestTraceApi.attach(scope,focus.requestId,trace.version,file,signal)
    if(!current(signal))return
    if(!result.ok){setFailure(result.error);return}setTrace(result.value);setFile(null)
  })}
  function download(doc:Attachment){void run(async signal=>{
    const result=await labRequestTraceApi.download(scope,doc,signal)
    if(!current(signal))return
    if(!result.ok){setFailure(result.error);return}
    downloadBlob(result.value,doc.fileName)
  })}
  const date=new Intl.DateTimeFormat(locale,{dateStyle:'medium',timeStyle:'short'})
  const linkButtonClass='h-auto min-h-11 min-w-0 max-w-full justify-start whitespace-normal [overflow-wrap:anywhere] px-0 py-2 text-left sm:min-h-9'
  return <section className="min-w-0 space-y-3 rounded-lg border border-border bg-card p-4" aria-label={t('trace.title')}>
    <Button type="button" variant="ghost" className="h-auto min-h-11 w-full justify-between gap-2 whitespace-normal px-0 text-left text-base font-semibold sm:min-h-9"
      aria-expanded={open} aria-controls={open?contentId:undefined} disabled={busy} onClick={()=>open?setOpen(false):show()}>
      {t('trace.title')}<ChevronDown aria-hidden="true" className={`size-4 shrink-0 transition-transform ${open?'rotate-180':''}`}/>
    </Button>
    {open && <div id={contentId} className="min-w-0 space-y-4">
      {failure && <InlineFeedback tone="destructive" role="alert">{failure==='transport'?t('trace.failed'):problemMessage({status:failure.status,code:failure.code},t('trace.failed'))}</InlineFeedback>}
      {busy && <InlineFeedback tone="info" role="status">{t('labRequests.loading')}</InlineFeedback>}
      {trace && <>
        <div className="space-y-2 border-b border-border pb-3">
          <h4 className="break-words text-base font-semibold">{focus.subject} · #{focus.requestId}</h4>
          <p className="text-sm text-muted-foreground">{t('trace.version')}: <span className="break-all font-mono text-foreground">{trace.version}</span></p>
          <div className="flex flex-wrap gap-2">
            {focus.requestId!==record.requestId && <Button type="button" variant="outline" className="h-auto min-h-11 whitespace-normal sm:min-h-9" disabled={busy} onClick={()=>void run(signal=>load(record.requestId,signal))}>{t('trace.back')}</Button>}
            <Button type="button" variant="outline" className="min-h-11 sm:min-h-9" disabled={busy} onClick={()=>void run(signal=>load(focus.requestId,signal))}>{t('labRequests.reload')}</Button>
          </div>
        </div>
        <div className="min-w-0 space-y-2">
          <h5 className="text-sm font-semibold">{t('trace.versions')}</h5>
          {trace.versions.length===0
            ? <p className="text-sm text-muted-foreground">{t('trace.empty')}</p>
            : <ol className="divide-y divide-border rounded-md border border-border">
              {trace.versions.map(v=><li key={v.version} className="min-w-0 space-y-1 px-3 py-2">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <span className="break-all font-mono text-sm">{v.version}</span>
                  <StatusBadge tone={requestStateTone[v.state]}>{t(`labRequests.${v.state}`)}</StatusBadge>
                </div>
                <div className="flex flex-wrap gap-x-4 gap-y-1 text-xs tabular-nums text-muted-foreground">
                  <span>{t('trace.lineCount')}: {v.lineCount}</span>
                  <time dateTime={v.occurredAtUtc}>{date.format(new Date(v.occurredAtUtc))}</time>
                </div>
              </li>)}
            </ol>}
        </div>
        <div className="min-w-0 space-y-3 border-t border-border pt-4">
          <h5 className="text-sm font-semibold">{t('trace.links')}</h5>
          {trace.links.length===0 ? <p className="text-sm text-muted-foreground">{t('trace.empty')}</p>
            : <ul className="divide-y divide-border rounded-md border border-border">{trace.links.map(l=><li key={l.requestId+':'+l.kind} className="min-w-0 space-y-1 px-3 pb-3">
              <Button type="button" variant="link" className={linkButtonClass} disabled={busy} onClick={()=>void run(signal=>load(l.requestId,signal))}>{l.subject} · #{l.requestId}</Button>
              <p className="text-sm">{t(`trace.${l.kind}`)}{l.kind!=='related'&&' · '+t(l.isEarlier?'trace.forward':'trace.backward')}</p>
              <p className="text-xs text-muted-foreground">{t('trace.linkedVersion')}: <span className="break-all font-mono text-foreground">{l.otherLinkedVersion}</span></p>
              <p className="text-xs text-muted-foreground">{t('trace.version')}: <span className="break-all font-mono text-foreground">{l.currentVersion}</span></p>
            </li>)}</ul>}
          {trace.canLink && <fieldset disabled={busy} className="min-w-0 space-y-3 rounded-md border border-border bg-muted/40 p-3">
            <legend className="px-1 text-sm font-medium">{t('trace.add')}</legend>
            <div className="grid min-w-0 gap-3 sm:grid-cols-2">
              <TextField fieldClassName="min-w-0" label={t('trace.target')} value={otherId} inputMode="numeric"
                onChange={e=>{setOtherId(e.target.value);setTarget(null)}} maxLength={19}/>
              <SelectField fieldClassName="min-w-0" label={t('trace.kind')} value={kind} onChange={e=>setKind(e.target.value as LinkKind)}>
                {(['related','predecessor','replacement'] as const).map(k=><option key={k} value={k}>{t(`trace.${k}`)}</option>)}
              </SelectField>
            </div>
            <Button type="button" variant="outline" className="min-h-11 sm:min-h-9" disabled={!parsePositiveBigintText(otherId)||focus.requestId===otherId} onClick={lookup}>{t('trace.lookup')}</Button>
            {target && <div className="flex min-w-0 flex-wrap items-center gap-3 border-t border-border pt-3">
              <p className="min-w-0 flex-1 break-words text-sm font-medium">{target.subject} · #{target.requestId}</p>
              <Button type="button" className="min-h-11 sm:min-h-9" onClick={link}>{t('trace.confirm')}</Button>
            </div>}
          </fieldset>}
        </div>
        {scope.permissions.includes('documents.read') && <div className="min-w-0 space-y-3 border-t border-border pt-4">
          <h5 className="text-sm font-semibold">{t('trace.attachments')}</h5>
          {trace.attachments.length===0 ? <p className="text-sm text-muted-foreground">{t('trace.empty')}</p>
            : <ul className="divide-y divide-border rounded-md border border-border">{trace.attachments.map(doc=><li key={doc.id} className="min-w-0 space-y-1 px-3 pb-3">
              <Button type="button" variant="link" className={linkButtonClass} disabled={busy} onClick={()=>download(doc)}>{doc.fileName}</Button>
              <p className="text-xs text-muted-foreground">{t('trace.linkedVersion')}: <span className="break-all font-mono text-foreground">{doc.sourceVersion}</span></p>
            </li>)}</ul>}
          {trace.canAttach && <fieldset disabled={busy} className="min-w-0 space-y-3 rounded-md border border-border bg-muted/40 p-3">
            <TextField fieldClassName="min-w-0" label={t('trace.file')} type="file" accept=".pdf,.csv,.xlsx" onChange={e=>setFile(e.target.files?.[0]??null)}/>
            <Button type="button" className="min-h-11 sm:min-h-9" disabled={!file} onClick={attach}>{t('trace.attach')}</Button>
          </fieldset>}
        </div>}
      </>}
    </div>}
  </section>
}
