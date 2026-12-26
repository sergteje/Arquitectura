import { useEffect,useRef,useState } from 'react'
import { Button } from '@/components/ui/button'
import { Dialog,DialogContent,DialogDescription,DialogHeader,DialogTitle } from '@/components/ui/dialog'
import { useOrganizationScope } from '@/components/organizations/organizationScope'
import { t,useUiLocale } from '@/lib/uiText'
import type { FormStatus } from '@/components/common'
import { canManageCustomFields,canWriteRequests } from '@/services/labRequestsApi'
import { OrganizationDashboardPanel } from './OrganizationDashboardPanel'
import { LabRequestsGrid } from './LabRequestsGrid'
import { LabRequestEditor } from './LabRequestEditor'
import { CustomSchemaEditor } from './CustomSchemaEditor'

type Editor={kind:'request';id:string|null}|{kind:'schema'}
interface Props {onStatusChange:(status:FormStatus)=>void;requestLeave:(action:()=>void)=>void;clearLeave:()=>void}
const clean={dirty:false,saving:false}
/** One modal at a time; the app owns the only router blocker. Scope loss unmounts immediately. */
export function LabRequestsWorkspace({onStatusChange,requestLeave,clearLeave}:Props){
  useUiLocale();const scope=useOrganizationScope();const [editor,setEditor]=useState<Editor|null>(null)
  const activeEditor=useRef(false)
  const cleanup=useRef({onStatusChange,clearLeave});useEffect(()=>{cleanup.current={onStatusChange,clearLeave}},[onStatusChange,clearLeave])
  useEffect(()=>()=>{if(activeEditor.current){cleanup.current.onStatusChange(clean);cleanup.current.clearLeave()}},[])
  function open(next:Editor){if(!scope.isCurrent())return;activeEditor.current=true;onStatusChange(clean);setEditor(next)}
  function close(){activeEditor.current=false;clearLeave();onStatusChange(clean);setEditor(null)}
  function cancel(){requestLeave(close)}
  return <div className="space-y-3">
    <div className="flex gap-2 flex-wrap">
      {canWriteRequests(scope.permissions)&&<Button type="button" onClick={()=>open({kind:'request',id:null})}>{t('labRequests.new')}</Button>}
      {canManageCustomFields(scope.permissions)&&<Button type="button" variant="outline" onClick={()=>open({kind:'schema'})}>{t('customFields.manage')}</Button>}
    </div>
    <LabRequestsGrid onRowActivate={id=>open({kind:'request',id})}/>
    <OrganizationDashboardPanel onOpenRequest={id=>open({kind:'request',id})}/>
    {editor&&<Dialog open onOpenChange={opened=>{if(!opened)cancel()}}>
      <DialogContent className="max-w-3xl max-h-[85vh] overflow-y-auto">
        <DialogHeader><DialogTitle>{t(editor.kind==='schema'?'customFields.manage':editor.id===null?'labRequests.new':'labRequests.detail')}</DialogTitle><DialogDescription>{t(editor.kind==='schema'?'customFields.description':'labRequests.detailDescription')}</DialogDescription></DialogHeader>
        {editor.kind==='request'?<LabRequestEditor id={editor.id} onCancel={cancel} onSuccess={close} onStatusChange={onStatusChange}/>:<CustomSchemaEditor onCancel={cancel} onSuccess={close} onStatusChange={onStatusChange} requestLeave={requestLeave}/>}
      </DialogContent>
    </Dialog>}
  </div>
}
