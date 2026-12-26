import { useEffect,useImperativeHandle,useRef,useState,type Ref } from 'react'
import { Button } from '@/components/ui/button'
import { Dialog,DialogContent,DialogDescription,DialogHeader,DialogTitle } from '@/components/ui/dialog'
import { parsePositiveBigintText } from '@/services/organizationsApi'
import { useOrganizationScope } from '@/components/organizations/organizationScope'
import { t,useUiLocale } from '@/lib/uiText'
import type { FormStatus } from '@/components/common'
import { canManageCustomFields,canWriteRequests } from '@/services/labRequestsApi'
import { LabRequestsGrid } from './LabRequestsGrid'
import { LabRequestEditor } from './LabRequestEditor'
import { CustomSchemaEditor } from './CustomSchemaEditor'

type Editor={kind:'request';id:string|null}|{kind:'schema'}
export interface LabRequestsWorkspaceHandle {openRequest:(id:string)=>void}
interface Props {ref?:Ref<LabRequestsWorkspaceHandle>;onStatusChange:(status:FormStatus)=>void;requestLeave:(action:()=>void)=>void;clearLeave:()=>void}
const clean={dirty:false,saving:false}
/** One modal at a time; the app owns the only router blocker. Scope loss unmounts immediately. */
export function LabRequestsWorkspace({onStatusChange,requestLeave,clearLeave,ref}:Props){
  useUiLocale();const scope=useOrganizationScope();const [editor,setEditor]=useState<Editor|null>(null)
  const [documents,setDocuments]=useState<string[]>([])
  const activeEditor=useRef(false)
  const cleanup=useRef({onStatusChange,clearLeave});useEffect(()=>{cleanup.current={onStatusChange,clearLeave}},[onStatusChange,clearLeave])
  useEffect(()=>()=>{if(activeEditor.current){cleanup.current.onStatusChange(clean);cleanup.current.clearLeave()}},[])
  function open(next:Editor){
    if(!scope.isCurrent())return
    if(next.kind==='request'&&next.id!==null){
      const id=parsePositiveBigintText(next.id)
      if(!id)return
      setDocuments(previous=>previous.includes(id)?previous:[...previous.slice(-7),id])
    }
    activeEditor.current=true;onStatusChange(clean);setEditor(next)
  }
  useImperativeHandle(ref,()=>({openRequest:id=>open({kind:'request',id})}))
  function recordTabs(inDialog=false){return documents.length>0&&<nav aria-label={t('workspace.recordTabs')} className="flex flex-wrap gap-2">{documents.map(id=><span key={id} className="flex items-center rounded border"><button type="button" className="px-2 py-1 text-sm" aria-current={editor?.kind==='request'&&editor.id===id?'page':undefined} onClick={()=>{if(editor?.kind==='request'&&editor.id===id)return;requestLeave(()=>open({kind:'request',id}))}}>{t('workspace.recordTab',{id})}</button>{!inDialog&&<button type="button" className="px-2" aria-label={t('workspace.closeRecord',{id})} onClick={()=>requestLeave(()=>setDocuments(previous=>previous.filter(value=>value!==id)))}>×</button>}</span>)}</nav>}
  function close(){activeEditor.current=false;clearLeave();onStatusChange(clean);setEditor(null)}
  function cancel(){requestLeave(close)}
  return <div className="space-y-3">
    <div className="flex gap-2 flex-wrap">
      {canWriteRequests(scope.permissions)&&<Button type="button" onClick={()=>open({kind:'request',id:null})}>{t('labRequests.new')}</Button>}
      {canManageCustomFields(scope.permissions)&&<Button type="button" variant="outline" onClick={()=>open({kind:'schema'})}>{t('customFields.manage')}</Button>}
    </div>
    {recordTabs()}
    <LabRequestsGrid onRowActivate={id=>open({kind:'request',id})}/>
    {editor&&<Dialog open onOpenChange={opened=>{if(!opened)cancel()}}>
      <DialogContent className="max-w-3xl max-h-[85vh] overflow-y-auto">
        <DialogHeader><DialogTitle>{t(editor.kind==='schema'?'customFields.manage':editor.id===null?'labRequests.new':'labRequests.detail')}</DialogTitle><DialogDescription>{t(editor.kind==='schema'?'customFields.description':'labRequests.detailDescription')}</DialogDescription></DialogHeader>
        {recordTabs(true)}
        {editor.kind==='request'?<LabRequestEditor key={editor.id??'new'} id={editor.id} onCancel={cancel} onSuccess={close} onStatusChange={onStatusChange}/>:<CustomSchemaEditor onCancel={cancel} onSuccess={close} onStatusChange={onStatusChange} requestLeave={requestLeave}/>}
      </DialogContent>
    </Dialog>}
  </div>
}
