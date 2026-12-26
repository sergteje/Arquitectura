import { describe,expect,it } from 'vitest'
import { canReadRequestAudit,parseAuditPage,validAuditFilter } from '@/services/labRequestAuditApi'

describe('request audit projection',()=>{
  const filter={requestId:'9007199254740993',actorId:'42',action:'updated' as const}
  const item={auditId:'9007199254740994',requestId:filter.requestId,actorUserId:42,action:'updated',previousState:'draft',state:'draft',previousLineCount:1,lineCount:2,occurredAtUtc:'2026-12-26T01:00:00Z'}
  const page={items:[item],page:1,pageSize:20,totalCount:1}
  it('requires both audit and request scope and retains precise bigint identifiers',()=>{
    expect(canReadRequestAudit(['requests.audit.read'])).toBe(false)
    expect(canReadRequestAudit(['requests.read.own','requests.audit.read'])).toBe(true)
    expect(validAuditFilter(filter)).toBe(true)
    expect(parseAuditPage(page,1,filter)?.items[0]?.requestId).toBe(filter.requestId)
    expect(validAuditFilter({...filter,actorId:'2147483648'})).toBe(false)
  })
  it('rejects unknown values and a response contradicting filters',()=>{
    expect(parseAuditPage({...page,items:[{...item,actorUserId:43}]},1,filter)).toBeNull()
    expect(parseAuditPage({...page,items:[{...item,state:['draft']}]},1,filter)).toBeNull()
    expect(parseAuditPage({...page,items:[{...item,lineCount:51}]},1,filter)).toBeNull()
  })
})
