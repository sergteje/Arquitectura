import {describe,expect,it} from 'vitest'
import {canReadDashboard,dashboardFilters,dashboardQuery,parseDashboardCounts,validDashboardPeriod} from '@/services/labRequestDashboardApi'
import type {GridDataResponse} from '@/components/data-grid'

const period={start:'2026-12-01',end:'2026-12-31'}
describe('dashboard authorized counts and exact drill-down',()=>{
  it('uses grouped database count and the same period filters for the detail',()=>{
    expect(canReadDashboard(['requests.read.own'])).toBe(true)
    expect(canReadDashboard(['requests.notes.read'])).toBe(false)
    expect(validDashboardPeriod(period)).toBe(true)
    expect(validDashboardPeriod({start:'2026-02-29',end:'2026-03-01'})).toBe(false)
    const metric=dashboardQuery(period)
    expect(metric.groupBy).toEqual(['State'])
    expect(dashboardFilters(period,'submitted').slice(0,-1)).toEqual(metric.filters)
    expect(dashboardFilters(period,'submitted').at(-1)).toEqual({id:'State',operator:'equals',value:'submitted'})
    expect(dashboardQuery(period,true).filters).toEqual(dashboardFilters(period,undefined,'UpdatedAt'))
  })
  it('accepts complete state groups, rejects malformed or truncated groups',()=>{
    const response:GridDataResponse={page:1,pageSize:10,totalPages:1,totalCount:2,hasNextPage:false,hasPreviousPage:false,items:[{State:'draft',__count:120},{State:'submitted',__count:20}]}
    expect(parseDashboardCounts(response)).toEqual({total:140,byState:{draft:120,submitted:20,approved:0,rejected:0,executed:0}})
    expect(parseDashboardCounts({...response,hasNextPage:true})).toBeNull()
    expect(parseDashboardCounts({...response,items:[{State:'submitted',__count:20},{State:'submitted',__count:20}]})).toBeNull()
  })
})
