import {describe,expect,it} from 'vitest'
import {parseTrace} from '@/services/labRequestTraceApi'

describe('request trace decoding',()=>{
  const version='0011223344556677'
  const response={version,canLink:true,canAttach:false,links:[{requestId:'9007199254740995',subject:'Fixture',state:'draft',kind:'predecessor',isEarlier:true,linkedVersion:version,otherLinkedVersion:version,currentVersion:version,linkedAtUtc:'2026-12-26T01:00:00Z'}],attachments:[],versions:[{version,state:'draft',lineCount:1,occurredAtUtc:'2026-12-26T01:00:00Z'}]}
  it('preserves exact BIGINT identities and rejects inconsistent direction and unknown states',()=>{
    expect(parseTrace(response,'9007199254740993')?.links[0].requestId).toBe('9007199254740995')
    expect(parseTrace({...response,links:[{...response.links[0],isEarlier:false}]},'9007199254740993')).toBeNull()
    expect(parseTrace({...response,versions:[{...response.versions[0],state:'unknown'}]},'9007199254740993')).toBeNull()
    expect(parseTrace(response,'invalid')).toBeNull()
  })
})
