import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { t, useUiLocale } from '@/lib/uiText'
import { organizationRequest, parsePositiveBigintText } from '@/services/organizationsApi'
import { runInOrganization, useOrganizationQuery, useOrganizationScope } from './organizationScope'

type Branch = {branchId:string;name:string;canUse:boolean}
type Center = {branchId:string;workCenterId:string;name:string}
type Year = {fiscalYearId:string;name:string;startsOn:string;endsOn:string}
type Period = Year & {periodId:string;isClosed:boolean}
type Draft = {requestId:string;subject:string;version:string}
type Assignment = {requestId:string;branchId:string;workCenterId:string;fiscalYearId:string;periodId:string;documentDate:string}
interface Context {branches:Branch[];centers:Center[];years:Year[];periods:Period[];drafts:Draft[];assignments:Assignment[]}
type Selection = {branchId:string;workCenterId:string;fiscalYearId:string;periodId:string;documentDate:string}
const empty: Selection = {branchId:'',workCenterId:'',fiscalYearId:'',periodId:'',documentDate:''}
function context(value:unknown): Context|null {
  if(typeof value!=='object'||value===null)return null
  const o=value as Record<string,unknown>
  const id=(v:unknown)=>parsePositiveBigintText(v)!==null
  const name=(v:unknown)=>typeof v==='string'&&v.length>0
  const date=(v:unknown)=>typeof v==='string'&&/^\d{4}-\d{2}-\d{2}$/.test(v)
  const rows=(key:string,check:(x:Record<string,unknown>)=>boolean)=>Array.isArray(o[key])&&o[key].every(x=>typeof x==='object'&&x!==null&&check(x))
  if(!rows('branches',x=>id(x.branchId)&&name(x.name)&&typeof x.canUse==='boolean')
    ||!rows('centers',x=>id(x.branchId)&&id(x.workCenterId)&&name(x.name))
    ||!rows('years',x=>id(x.fiscalYearId)&&name(x.name)&&date(x.startsOn)&&date(x.endsOn))
    ||!rows('periods',x=>id(x.fiscalYearId)&&id(x.periodId)&&name(x.name)&&date(x.startsOn)&&date(x.endsOn)&&typeof x.isClosed==='boolean')
    ||!rows('drafts',x=>id(x.requestId)&&name(x.subject)&&typeof x.version==='string'&&/^[a-f0-9]{16}$/i.test(x.version))
    ||!rows('assignments',x=>id(x.requestId)&&id(x.branchId)&&id(x.workCenterId)&&id(x.fiscalYearId)&&id(x.periodId)&&date(x.documentDate)))return null
  return value as Context
}
function ContextEditor(){
  useUiLocale()
  const scope=useOrganizationScope()
  const storageKey='work-context:'+JSON.stringify([scope.sessionEpoch,scope.userId,scope.organizationId])
  const [selected,setSelected]=useState<Selection>(()=>{try{
    const v=JSON.parse(sessionStorage.getItem(storageKey)??'null') as Partial<Selection>|null
    return v&&Object.keys(empty).every(k=>typeof v[k as keyof Selection]==='string')?v as Selection:empty
  }catch{return empty}})
  const [name,setName]=useState('')
  const [from,setFrom]=useState('')
  const [to,setTo]=useState('')
  const [user,setUser]=useState('')
  const [draft,setDraft]=useState('')
  const [adminBranch,setAdminBranch]=useState('')
  const [adminYear,setAdminYear]=useState('')
  const [adminPeriod,setAdminPeriod]=useState('')
  const [pending,setPending]=useState(false)
  const [message,setMessage]=useState('')
  const path='/'+scope.organizationId+'/work-context'
  const query=useOrganizationQuery(['work-context'],(_scope,signal)=>organizationRequest(path,scope.sessionEpoch,signal))
  const data=query.data?.ok?context(query.data.value):null
  const admin=scope.permissions.includes('organizations.roles.manage')
  const writer=['requests.read','requests.write'].every(p=>scope.permissions.includes(p))
  const branches=data?.branches.filter(b=>b.canUse)??[]
  const centers=data?.centers.filter(c=>c.branchId===selected.branchId)??[]
  const periods=data?.periods.filter(p=>p.fiscalYearId===selected.fiscalYearId)??[]
  const period=periods.find(p=>p.periodId===selected.periodId)
  const valid=branches.some(b=>b.branchId===selected.branchId)&&centers.some(c=>c.workCenterId===selected.workCenterId)
    &&Boolean(period&&!period.isClosed&&selected.documentDate>=period.startsOn&&selected.documentDate<=period.endsOn)
  function change(s:Selection){setSelected(s);try{sessionStorage.setItem(storageKey,JSON.stringify(s))}catch{/* optional preference */}}
  async function mutate(action:string,body:Record<string,unknown>={}){
    if(pending||!scope.isCurrent())return
    setPending(true);setMessage('')
    try{
      const result=await runInOrganization(scope,signal=>organizationRequest(path,scope.sessionEpoch,signal,{method:'POST',body:{...body,action}}))
      if(!scope.isCurrent())return
      if(result.ok&&context(result.value)){setMessage(t('work.saved'));await query.refetch()}
      else {setMessage(t('work.failed'));void query.refetch()}
    }catch{if(scope.isCurrent())setMessage(t('work.failed'))}
    finally{if(scope.isCurrent())setPending(false)}
  }
  const opts=(items:{id:string;name:string}[])=>[<option key="" value="">{t('work.select')}</option>,...items.map(x=><option key={x.id} value={x.id}>{x.name}</option>)]
  if(!data)return <div><p role={query.isPending?'status':'alert'}>{t(query.isPending?'organization.loading':'work.failed')}</p><Button onClick={()=>void query.refetch()}>{t('organization.refresh')}</Button></div>
  return <section className="space-y-3">
    <p className="text-sm text-muted-foreground">{t('work.scopeDescription')}</p>
    <div className="flex flex-wrap gap-3">
      <label>{t('work.branch')} <select value={selected.branchId} onChange={e=>change({...selected,branchId:e.target.value,workCenterId:''})}>{opts(branches.map(x=>({id:x.branchId,name:x.name})))}</select></label>
      <label>{t('work.center')} <select value={selected.workCenterId} onChange={e=>change({...selected,workCenterId:e.target.value})}>{opts(centers.map(x=>({id:x.workCenterId,name:x.name})))}</select></label>
      <label>{t('work.year')} <select value={selected.fiscalYearId} onChange={e=>change({...selected,fiscalYearId:e.target.value,periodId:''})}>{opts(data.years.map(x=>({id:x.fiscalYearId,name:x.name})))}</select></label>
      <label>{t('work.period')} <select value={selected.periodId} onChange={e=>change({...selected,periodId:e.target.value})}>{opts(periods.map(x=>({id:x.periodId,name:x.name+(x.isClosed?' · '+t('work.closed'):'')})))}</select></label>
      <label>{t('work.date')} <input type="date" value={selected.documentDate} onChange={e=>change({...selected,documentDate:e.target.value})}/></label>
    </div>
    <p role="status">{t(valid?'work.valid':'work.incomplete')}</p>
    {writer&&<div className="flex gap-2 flex-wrap">
      <label>{t('work.draft')} <select value={draft} onChange={e=>setDraft(e.target.value)}>{opts(data.drafts.map(x=>({id:x.requestId,name:x.subject})))}</select></label>
      <Button disabled={!valid||!data.drafts.some(x=>x.requestId===draft)||pending} onClick={()=>void mutate('assign',{...selected,requestId:draft,expectedVersion:data.drafts.find(x=>x.requestId===draft)?.version})}>{t('work.assign')}</Button>
    </div>}
    {data.assignments.length>0&&<ul className="text-sm">{data.assignments.map(x=><li key={x.requestId}>{t('work.assigned')} #{x.requestId} · {data.branches.find(b=>b.branchId===x.branchId)?.name} / {data.centers.find(c=>c.workCenterId===x.workCenterId)?.name} · {x.documentDate}{data.periods.find(p=>p.periodId===x.periodId)?.isClosed&&<span className="text-amber-700 dark:text-amber-300"> · {t('work.assignmentClosed')}</span>}</li>)}</ul>}
    {admin&&<details className="border rounded p-3"><summary>{t('work.manage')}</summary><div className="space-y-3">
      <label>{t('work.name')} <input className="border rounded" value={name} maxLength={100} onChange={e=>setName(e.target.value)}/></label>
      <Button disabled={!name.trim()||pending} onClick={()=>void mutate('branch',{name})}>{t('work.newBranch')}</Button>
      <label>{t('work.adminBranch')} <select value={adminBranch} onChange={e=>setAdminBranch(e.target.value)}>{opts(data.branches.map(x=>({id:x.branchId,name:x.name})))}</select></label>
      <Button disabled={!name.trim()||!adminBranch||pending} onClick={()=>void mutate('center',{name,branchId:adminBranch})}>{t('work.newCenter')}</Button>
      <label>{t('work.from')} <input type="date" value={from} onChange={e=>setFrom(e.target.value)}/></label>
      <label>{t('work.to')} <input type="date" value={to} onChange={e=>setTo(e.target.value)}/></label>
      <Button disabled={!name.trim()||!from||!to||from>to||pending} onClick={()=>void mutate('year',{name,startsOn:from,endsOn:to})}>{t('work.newYear')}</Button>
      <label>{t('work.adminYear')} <select value={adminYear} onChange={e=>{setAdminYear(e.target.value);setAdminPeriod('')}}>{opts(data.years.map(x=>({id:x.fiscalYearId,name:x.name})))}</select></label>
      <Button disabled={!name.trim()||!from||!to||from>to||!adminYear||pending} onClick={()=>void mutate('period',{name,fiscalYearId:adminYear,startsOn:from,endsOn:to})}>{t('work.newPeriod')}</Button>
      <label>{t('work.adminPeriod')} <select value={adminPeriod} onChange={e=>setAdminPeriod(e.target.value)}>{opts(data.periods.filter(x=>x.fiscalYearId===adminYear).map(x=>({id:x.periodId,name:x.name+(x.isClosed?' · '+t('work.closed'):'')})))}</select></label>
      <Button disabled={!adminPeriod||pending||data.periods.find(x=>x.periodId===adminPeriod)?.isClosed} onClick={()=>void mutate('close',{fiscalYearId:adminYear,periodId:adminPeriod})}>{t('work.close')}</Button>
      <Button disabled={!adminPeriod||pending||!data.periods.find(x=>x.periodId===adminPeriod)?.isClosed} onClick={()=>void mutate('reopen',{fiscalYearId:adminYear,periodId:adminPeriod})}>{t('work.reopen')}</Button>
      <label>{t('work.user')} <input className="border rounded" inputMode="numeric" value={user} onChange={e=>setUser(e.target.value)}/></label>
      {(['grant','revoke'] as const).map(action=><Button key={action} disabled={!adminBranch||!/^\d+$/.test(user)||Number(user)<1||Number(user)>2147483647||pending} onClick={()=>void mutate(action,{branchId:adminBranch,targetUserId:Number(user)})}>{t(action==='grant'?'work.grant':'work.revoke')}</Button>)}
    </div></details>}
    <Button variant="outline" onClick={()=>void query.refetch()} disabled={query.isFetching}>{t('organization.refresh')}</Button>
    {message&&<p role="status">{message}</p>}
  </section>
}
export function WorkContextPanel({defaultOpen=false}: {defaultOpen?:boolean} = {}){
  useUiLocale();const [open,setOpen]=useState(defaultOpen)
  return <div className="space-y-3 border rounded p-3"><Button variant="outline" onClick={()=>setOpen(!open)} aria-expanded={open}>{t('work.title')}</Button>{open&&<ContextEditor/>}</div>
}
