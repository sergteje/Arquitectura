import { useEffect,useRef,useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { useOrganizationScope } from '@/components/organizations/organizationScope'
import { t,useUiLocale,type UiTextKey } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import { canGeneratePdf,organizationJobsApi } from '@/services/organizationJobsApi'
import type { OrganizationFailure } from '@/services/organizationsApi'
import { scopedJobsFilters } from './jobsQueries'

type Notice={key:UiTextKey;problem?:OrganizationFailure['error'];error:boolean;reference?:string}
/** Lives at the grid level so a selected-row toolbar disappearing cannot start a second POST. */
export function useGeneratePdfJob(){
  const locale=useUiLocale();const scope=useOrganizationScope();const client=useQueryClient()
  const op=useRef<AbortController|null>(null);const [pending,setPending]=useState(false);const [notice,setNotice]=useState<Notice|null>(null)
  useEffect(()=>()=>{op.current?.abort()},[])
  const enabled=canGeneratePdf(scope.permissions)
  async function generate(requestId:string){
    if(!enabled||op.current||!scope.isCurrent())return
    const controller=new AbortController();op.current=controller;setPending(true);setNotice(null)
    try{
      const result=await organizationJobsApi.generatePdf(scope,requestId,locale,controller.signal)
      if(!scope.isCurrent()||controller.signal.aborted)return
      if(result.ok)setNotice({key:'jobs.created',error:false,reference:result.value.id.slice(0,8)})
      else if(result.error.kind==='invalidResponse'||(result.error.status??0)>=500)setNotice({key:'jobs.createUnconfirmed',error:true})
      else setNotice({key:'jobs.createFailed',problem:result.error,error:true})
    }catch{if(scope.isCurrent()&&!controller.signal.aborted)setNotice({key:'jobs.createUnconfirmed',error:true})}
    finally{
      if(op.current===controller){op.current=null;if(scope.isCurrent()&&!controller.signal.aborted){setPending(false);void client.invalidateQueries(scopedJobsFilters(scope))}}
    }
  }
  return {enabled,pending,generate,notice:notice?{text:problemMessage(notice.problem,t(notice.key,{id:notice.reference??''})),error:notice.error}:null}
}
