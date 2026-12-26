import type { GridDataResponse,GridFilterEntry,GridQueryRequest } from '@/components/data-grid'
import { isLabRequestState,type LabRequestState } from './labRequestsApi'

export const dashboardStates:readonly LabRequestState[]=['draft','submitted','approved','rejected','executed']
export interface DashboardPeriod {start:string;end:string}
export function canReadDashboard(grants:readonly string[]) {return grants.some(code=>code==='requests.read'||code==='requests.read.own')}
function validDate(value:string):boolean {
  if(!/^\d{4}-\d{2}-\d{2}$/.test(value)||value<'0001-01-01'||value>'9999-12-31')return false
  const date=new Date(value+'T00:00:00Z')
  return Number.isFinite(date.valueOf())&&date.toISOString().slice(0,10)===value
}
export function validDashboardPeriod(period:DashboardPeriod):boolean{
  return (period.start===''&&period.end==='')||(validDate(period.start)&&validDate(period.end)&&period.start<=period.end)
}
/** The identical filter descriptor is sent both to the server count and the drill-down. */
export function dashboardFilters(period:DashboardPeriod,state?:LabRequestState,column:'CreatedAt'|'UpdatedAt'='CreatedAt'):GridFilterEntry[]{
  const filters:GridFilterEntry[]=[]
  if(period.start&&period.end)filters.push({id:column,operator:'between',value:[period.start+'T00:00:00',period.end+'T23:59:59.9999999']})
  if(state)filters.push({id:'State',operator:'equals',value:state})
  return filters
}
export function dashboardQuery(period:DashboardPeriod,activity=false):GridQueryRequest{
  return {page:1,pageSize:activity?1:10,search:null,sorting:[],filters:dashboardFilters(period,undefined,activity?'UpdatedAt':'CreatedAt'),groupBy:activity?null:['State']}
}
export interface DashboardCounts {byState:Record<LabRequestState,number>;total:number}
export function parseDashboardCounts(data:GridDataResponse):DashboardCounts|null{
  const result:DashboardCounts={byState:{draft:0,submitted:0,approved:0,rejected:0,executed:0},total:0}
  if(!Array.isArray(data.items)||data.items.length>5||data.totalCount!==data.items.length||data.hasNextPage)return null
  const seen=new Set<LabRequestState>()
  for(const item of data.items){
    if(!item||!isLabRequestState(item.State)||seen.has(item.State)||typeof item.__count!=='number'||!Number.isSafeInteger(item.__count)||item.__count<1)return null
    seen.add(item.State);result.byState[item.State]=item.__count;result.total+=item.__count
  }
  return Number.isSafeInteger(result.total)?result:null
}
