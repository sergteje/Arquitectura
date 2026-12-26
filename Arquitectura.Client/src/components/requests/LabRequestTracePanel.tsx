import {useEffect,useRef,useState} from 'react'
import {Button} from '@/components/ui/button'
import {Input} from '@/components/ui/input'
import {useOrganizationScope} from '@/components/organizations/organizationScope'
import {t,useUiLocale} from '@/lib/uiText'
import {labRequestTraceApi,type Attachment,type LinkKind,type RequestTrace} from '@/services/labRequestTraceApi'
import {labRequestsApi,type LabRequest} from '@/services/labRequestsApi'
import {parsePositiveBigintText,type OrganizationFailure} from '@/services/organizationsApi'
import {problemMessage} from '@/lib/problem'

/** Explicit expansion avoids fetching additional private records until requested. */
export function LabRequestTracePanel({record}:{record:LabRequest}){
  const locale=useUiLocale()
  const scope=useOrganizationScope()
  const [open,setOpen]=useState(false)
  const [focus,setFocus]=useState(record)
  const [trace,setTrace]=useState<RequestTrace|null>(null)
  const [otherId,setOtherId]=useState('')
  const [kind,setKind]=useState<LinkKind>('related')
  const [target,setTarget]=useState<LabRequest|null>(null)
  const [file,setFile]=useState<File|null>(null)
  const [busy,setBusy]=useState(false);const [failure,setFailure]=useState<OrganizationFailure['error']|'transport'|null>(null)
  const operation=useRef<AbortController|null>(null)
  useEffect(()=>()=>operation.current?.abort(),[])
  async function run(action:(signal:AbortSignal)=>Promise<void>){
    if(operation.current||!scope.isCurrent())return
    const controller=new AbortController();operation.current=controller;setBusy(true);setFailure(null)
    try{await action(controller.signal)}catch{if(scope.isCurrent()&&!controller.signal.aborted)setFailure('transport')}
    finally{if(operation.current===controller){operation.current=null;if(scope.isCurrent()&&!controller.signal.aborted)setBusy(false)}}
  }
  async function load(id:string,signal:AbortSignal){
    const detail=await labRequestsApi.get(scope,id,signal)
    if(!detail.ok){setFailure(detail.error);return}
    const result=await labRequestTraceApi.read(scope,id,signal)
    if(!scope.isCurrent()||signal.aborted)return
    if(!result.ok){setFailure(result.error);return}
    setFocus(detail.value);setTrace(result.value);setTarget(null);setOtherId('');setFile(null)
  }
  function show(){setOpen(true);void run(signal=>load(record.requestId,signal))}
  function lookup(){void run(async signal=>{
    const result=await labRequestsApi.get(scope,otherId,signal)
    if(!scope.isCurrent()||signal.aborted)return
    if(!result.ok){setFailure(result.error);return}setTarget(result.value)
  })}
  function link(){if(!target||!trace)return;void run(async signal=>{
    const result=await labRequestTraceApi.link(scope,focus.requestId,target.requestId,kind,trace.version,target.version,signal)
    if(!scope.isCurrent()||signal.aborted)return
    if(!result.ok){setFailure(result.error);return}setTrace(result.value);setTarget(null);setOtherId('')
  })}
  function attach(){if(!file||!trace)return;void run(async signal=>{
    const result=await labRequestTraceApi.attach(scope,focus.requestId,trace.version,file,signal)
    if(!scope.isCurrent()||signal.aborted)return
    if(!result.ok){setFailure(result.error);return}setTrace(result.value);setFile(null)
  })}
  function download(doc:Attachment){void run(async signal=>{
    const result=await labRequestTraceApi.download(scope,doc,signal)
    if(!scope.isCurrent()||signal.aborted)return
    if(!result.ok){setFailure(result.error);return}
    const url=URL.createObjectURL(result.value);const a=document.createElement('a');a.href=url;a.download=doc.fileName
    document.body.appendChild(a);a.click();a.remove();setTimeout(()=>URL.revokeObjectURL(url),1000)
  })}
  return <section className="space-y-2 border rounded p-3" aria-label={t('trace.title')}>
    <Button type="button" variant="outline" aria-expanded={open} disabled={busy} onClick={()=>open?setOpen(false):show()}>{t('trace.title')}</Button>
    {open&&<>
      {failure&&<p role="alert">{failure==='transport'?t('trace.failed'):problemMessage({status:failure.status,code:failure.code},t('trace.failed'))}</p>}
      {busy&&<p role="status">{t('labRequests.loading')}</p>}
      {trace&&<><h4 className="font-medium">{focus.subject} · #{focus.requestId}</h4>
        {focus.requestId!==record.requestId&&<Button type="button" variant="outline" disabled={busy} onClick={()=>void run(signal=>load(record.requestId,signal))}>{t('trace.back')}</Button>}
        <p>{t('trace.version')}: {trace.version}</p>
        <Button type="button" variant="outline" disabled={busy} onClick={()=>void run(signal=>load(focus.requestId,signal))}>{t('labRequests.reload')}</Button>
        <h5 className="font-medium">{t('trace.versions')}</h5>
        {trace.versions.length===0&&<p>{t('trace.empty')}</p>}
        <ol className="space-y-1 text-sm">{trace.versions.map(v=><li key={v.version}>{v.version} · {t(`labRequests.${v.state}`)} · {t('trace.lineCount')}: {v.lineCount} · {new Intl.DateTimeFormat(locale,{dateStyle:'medium',timeStyle:'short'}).format(new Date(v.occurredAtUtc))}</li>)}</ol>
        <h5 className="font-medium">{t('trace.links')}</h5>
        {trace.links.length===0&&<p>{t('trace.empty')}</p>}
        <ul className="space-y-2">{trace.links.map(l=><li key={l.requestId+':'+l.kind} className="border rounded p-2 text-sm"><Button type="button" variant="link" disabled={busy} onClick={()=>void run(signal=>load(l.requestId,signal))}>{l.subject} · #{l.requestId}</Button><p>{t(`trace.${l.kind}`)}{l.kind!=='related'&&' · '+t(l.isEarlier?'trace.forward':'trace.backward')}</p><p>{t('trace.linkedVersion')}: {l.otherLinkedVersion} · {t('trace.version')}: {l.currentVersion}</p></li>)}</ul>
        {trace.canLink&&<fieldset disabled={busy} className="space-y-2 border rounded p-2"><legend>{t('trace.add')}</legend>
          <label>{t('trace.target')}<Input value={otherId} onChange={e=>{setOtherId(e.target.value);setTarget(null)}} maxLength={19}/></label>
          <label>{t('trace.kind')}<select className="block border rounded p-2" value={kind} onChange={e=>setKind(e.target.value as LinkKind)}>
            {(['related','predecessor','replacement'] as const).map(k=><option key={k} value={k}>{t(`trace.${k}`)}</option>)}
          </select></label>
          <Button type="button" variant="outline" disabled={!parsePositiveBigintText(otherId)||focus.requestId===otherId} onClick={lookup}>{t('trace.lookup')}</Button>
          {target&&<><p>{target.subject} · #{target.requestId}</p><Button type="button" onClick={link}>{t('trace.confirm')}</Button></>}
        </fieldset>}
        {scope.permissions.includes('documents.read')&&<><h5 className="font-medium">{t('trace.attachments')}</h5>
          {trace.attachments.length===0&&<p>{t('trace.empty')}</p>}
          <ul>{trace.attachments.map(doc=><li key={doc.id} className="space-y-1"><Button type="button" variant="link" disabled={busy} onClick={()=>download(doc)}>{doc.fileName}</Button><p className="text-sm">{t('trace.linkedVersion')}: {doc.sourceVersion}</p></li>)}</ul>
          {trace.canAttach&&<fieldset disabled={busy} className="space-y-2"><label>{t('trace.file')}<Input type="file" accept=".pdf,.csv,.xlsx" onChange={e=>setFile(e.target.files?.[0]??null)}/></label><Button type="button" disabled={!file} onClick={attach}>{t('trace.attach')}</Button></fieldset>}
        </>}
      </>}
    </>}
  </section>
}
