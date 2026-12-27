import { useEffect,useRef,useState } from 'react'
import { Button } from '@/components/ui/button'
import { InlineFeedback } from '@/shared/ui/operationalFeedback'
import { ConfirmDialog } from '@/components/common'
import { useTheme } from '@/lib/theme'
import { t,useUiLocale,type UiTextKey } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import { useOrganizationScope } from '@/components/organizations/organizationScope'
import { availableWorkflowActions,createWorkflowIntent,executeWorkflowIntent,type LabWorkflowAction,type WorkflowIntent,type WorkflowReceipt } from '@/services/labRequestWorkflowApi'
import type { LabRequest } from '@/services/labRequestsApi'
import type { OrganizationFailure } from '@/services/organizationsApi'

type Phase={kind:'idle'}|{kind:'pending';intent:WorkflowIntent}|{kind:'uncertain';intent:WorkflowIntent}|{kind:'failure';error?:OrganizationFailure['error'];key:UiTextKey}
export interface WorkflowActionState { pending:boolean;blocked:boolean }
interface Props {record:LabRequest;disabled:boolean;dirty:boolean;onStateChange:(state:WorkflowActionState)=>void;onCommitted:(receipt:WorkflowReceipt)=>void;onReload:()=>void}

/** One explicit confirmed mutation at a time; retries reuse the immutable original intent. */
export function LabRequestWorkflowActions({record,disabled,dirty,onStateChange,onCommitted,onReload}:Props){
  useUiLocale();const scope=useOrganizationScope();const {resolvedTheme}=useTheme()
  const [confirmAction,setConfirmAction]=useState<LabWorkflowAction|null>(null);const [phase,setPhase]=useState<Phase>({kind:'idle'})
  const operation=useRef<AbortController|null>(null)
  const pending=phase.kind==='pending';const blocked=pending||phase.kind==='uncertain'||phase.kind==='failure'
  useEffect(()=>{onStateChange({pending,blocked})},[pending,blocked,onStateChange])
  useEffect(()=>()=>{operation.current?.abort()},[])
  const options=availableWorkflowActions(record,scope.permissions)
  async function execute(intent:WorkflowIntent){
    if(operation.current||disabled||!scope.isCurrent())return
    const controller=new AbortController();operation.current=controller
    onStateChange({pending:true,blocked:true});setConfirmAction(null);setPhase({kind:'pending',intent})
    try{
      const result=await executeWorkflowIntent(scope,intent,controller.signal)
      if(!scope.isCurrent()||controller.signal.aborted)return
      if(result.ok){onStateChange({pending:false,blocked:false});onCommitted(result.value);return}
      if(result.error.kind==='invalidResponse'||(result.error.status??0)>=500){setPhase({kind:'uncertain',intent});return}
      setPhase({kind:'failure',key:'workflow.failed',error:result.error})
    }catch{if(scope.isCurrent()&&!controller.signal.aborted)setPhase({kind:'uncertain',intent})}
    finally{if(operation.current===controller)operation.current=null}
  }
  function confirm(){
    if(confirmAction===null||disabled||blocked||!scope.isCurrent())return
    try{
      const result=createWorkflowIntent(scope,record,confirmAction)
      if(result.ok)void execute(result.value)
      else{setConfirmAction(null);setPhase({kind:'failure',key:'workflow.prepareFailed',error:result.error})}
    }catch{setConfirmAction(null);setPhase({kind:'failure',key:'workflow.prepareFailed'})}
  }
  if(!options.length&&phase.kind==='idle')return null
  return <section aria-label={t('workflow.actions')} className="min-w-0 space-y-3 rounded-lg border border-border bg-card p-4">
    <h4 className="text-base font-semibold">{t('workflow.actions')}</h4>
    {dirty && <p className="text-sm text-muted-foreground">{t('workflow.saveFirst')}</p>}
    <div className="flex flex-wrap gap-2">
      {options.map(action => <Button type="button" key={action} className="h-auto min-h-11 max-w-full whitespace-normal sm:min-h-9"
        variant={action==='reject'?'destructive':'default'} disabled={disabled||blocked} onClick={()=>setConfirmAction(action)}>{t(`workflow.action.${action}`)}</Button>)}
    </div>
    {phase.kind==='pending' && <InlineFeedback tone="info" role="status">{t('workflow.pending')}</InlineFeedback>}
    {phase.kind==='uncertain' && <div className="space-y-2">
      <InlineFeedback tone="warning" role="alert">{t('workflow.uncertain')}</InlineFeedback>
      <Button type="button" variant="outline" className="h-auto min-h-11 max-w-full whitespace-normal sm:min-h-9"
        disabled={disabled} onClick={()=>void execute(phase.intent)}>{t('workflow.recoverReceipt')}</Button>
    </div>}
    {phase.kind==='failure' && <div className="space-y-2">
      <InlineFeedback tone="destructive" role="alert">{problemMessage(phase.error,t(phase.key))}</InlineFeedback>
      <Button type="button" variant="outline" className="min-h-11 sm:min-h-9" disabled={disabled} onClick={onReload}>{t('labRequests.reload')}</Button>
    </div>}
    {confirmAction&&<ConfirmDialog isOpen isDark={resolvedTheme==='dark'} isPending={pending} title={t(`workflow.confirm.${confirmAction}.title`)} description={t(`workflow.confirm.${confirmAction}.description`)} confirmLabel={t('workflow.confirmAction')} cancelLabel={t('common.cancel')} variant={confirmAction==='reject'?'danger':'default'} closeOnConfirm={false} onOpenChange={open=>{if(!open&&!pending)setConfirmAction(null)}} onConfirm={confirm}/>}
  </section>
}
