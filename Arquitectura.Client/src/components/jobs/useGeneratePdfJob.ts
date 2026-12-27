import { useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { useOrganizationScope,useScopedOperation } from '@/components/organizations/organizationScope'
import { t,useUiLocale,type UiTextKey } from '@/lib/uiText'
import { problemMessage } from '@/lib/problem'
import { canGeneratePdf,organizationJobsApi } from '@/services/organizationJobsApi'
import type { OrganizationFailure } from '@/services/organizationsApi'
import { scopedJobsFilters } from './jobsQueries'

type Notice={key:UiTextKey;problem?:OrganizationFailure['error'];error:boolean;reference?:string}
/** Lives at the grid level so a selected-row toolbar disappearing cannot start a second POST. */
export function useGeneratePdfJob(){
  const locale=useUiLocale();const scope=useOrganizationScope();const client=useQueryClient()
  const {start,current,finish,pending}=useScopedOperation(scope)
  const [notice,setNotice]=useState<Notice|null>(null)
  const enabled=canGeneratePdf(scope.permissions)
  async function generate(requestId:string){
    if(!enabled)return
    const signal=start();if(!signal)return
    setNotice(null)
    try{
      const result=await organizationJobsApi.generatePdf(scope,requestId,locale,signal)
      if(!current(signal))return
      if(result.ok)setNotice({key:'jobs.created',error:false,reference:result.value.id.slice(0,8)})
      else if(result.error.kind==='invalidResponse'||(result.error.status??0)>=500)setNotice({key:'jobs.createUnconfirmed',error:true})
      else setNotice({key:'jobs.createFailed',problem:result.error,error:true})
    }catch{if(current(signal))setNotice({key:'jobs.createUnconfirmed',error:true})}
    finally{
      if(finish(signal))void client.invalidateQueries(scopedJobsFilters(scope))
    }
  }
  return {enabled,pending,generate,notice:notice?{text:problemMessage(notice.problem,t(notice.key,{id:notice.reference??''})),error:notice.error}:null}
}
