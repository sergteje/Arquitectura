import {act,cleanup,fireEvent,render,screen,waitFor} from '@testing-library/react'
import {afterEach,describe,expect,it,vi} from 'vitest'
import {OrganizationScopeContext,type OrganizationScope} from '@/components/organizations/organizationScope'
import {LabRequestTracePanel} from '@/components/requests/LabRequestTracePanel'
import {labRequestsApi,type LabRequest} from '@/services/labRequestsApi'
import {labRequestTraceApi,type RequestTrace} from '@/services/labRequestTraceApi'
import {organizationFailure,organizationSuccess,parseOrganizationId} from '@/services/organizationsApi'
import {setUiLocale} from '@/lib/uiText'

const orgId=parseOrganizationId('9007199254740993')!
const version='0000000000000001'
const fixture:LabRequest={organizationId:orgId,requestId:'9007199254740994',subject:'Trace fixture',notes:null,state:'draft',version,
  createdAtUtc:'2026-12-26T00:00:00Z',updatedAtUtc:'2026-12-26T00:00:00Z',lines:[{lineNumber:1,text:'Fixture'}]}
const target={...fixture,requestId:'9007199254740995',subject:'Target fixture'}
const trace:RequestTrace={version,canLink:true,canAttach:true,links:[],attachments:[],versions:[]}
function view(){
  const controller=new AbortController()
  const scope:OrganizationScope={organizationId:orgId,userId:7,sessionEpoch:1,revision:1,permissions:['requests.read','requests.write','requests.notes.read','documents.read','documents.write'],signal:controller.signal,isCurrent:()=>!controller.signal.aborted,assertCurrent:()=>controller.signal.throwIfAborted(),invalidateAccess:vi.fn()}
  return render(<OrganizationScopeContext.Provider value={scope}><LabRequestTracePanel record={fixture}/></OrganizationScopeContext.Provider>)
}
afterEach(()=>{cleanup();vi.restoreAllMocks();setUiLocale('es-ES')})
describe('trace operational scope',()=>{
  it('uses the exact version and state code for its visible status badge',async()=>{
    vi.spyOn(labRequestsApi,'get').mockResolvedValue(organizationSuccess(fixture))
    vi.spyOn(labRequestTraceApi,'read').mockResolvedValue(organizationSuccess({
      ...trace,versions:[{version:'0000000000000002',state:'submitted',lineCount:1,occurredAtUtc:'2026-12-26T01:00:00Z'}],
    }))
    view()
    fireEvent.click(screen.getByRole('button',{name:'Trazabilidad y adjuntos'}))
    expect(await screen.findByText('0000000000000002',{exact:true})).toBeVisible()
    expect(screen.getByText('Enviada',{exact:true})).toHaveAttribute('data-status-tone','info')
    expect(screen.getByRole('button',{name:'Trazabilidad y adjuntos'})).toHaveAttribute('aria-expanded','true')
  })
  it('does not continue loading trace or show a result after the panel unmounts',async()=>{
    const deferred=Promise.withResolvers<Awaited<ReturnType<typeof labRequestsApi.get>>>()
    const get=vi.spyOn(labRequestsApi,'get').mockReturnValue(deferred.promise)
    const read=vi.spyOn(labRequestTraceApi,'read').mockResolvedValue(organizationSuccess(trace))
    const {unmount}=view()
    fireEvent.click(screen.getByRole('button',{name:'Trazabilidad y adjuntos'}))
    await waitFor(()=>expect(get).toHaveBeenCalledOnce())
    unmount()
    expect(get.mock.calls[0][2]?.aborted).toBe(true)
    await act(async()=>deferred.resolve(organizationSuccess(fixture)))
    expect(read).not.toHaveBeenCalled()
  })
  it('keeps reading a closed context but does not offer source mutations',async()=>{
    vi.spyOn(labRequestsApi,'get').mockResolvedValue(organizationSuccess(fixture))
    vi.spyOn(labRequestTraceApi,'read').mockResolvedValue(organizationSuccess({...trace,canLink:false,canAttach:false}))
    view()
    fireEvent.click(screen.getByRole('button',{name:'Trazabilidad y adjuntos'}))
    expect(await screen.findByRole('heading',{name:/Trace fixture/})).toBeVisible()
    expect(screen.queryByLabelText('ID de la otra solicitud')).not.toBeInTheDocument()
    expect(screen.queryByRole('button',{name:'Adjuntar archivo'})).not.toBeInTheDocument()
  })
  it('explains a typed target conflict without inventing authorization from the browser',async()=>{
    vi.spyOn(labRequestsApi,'get').mockResolvedValueOnce(organizationSuccess(fixture)).mockResolvedValueOnce(organizationSuccess(target))
    vi.spyOn(labRequestTraceApi,'read').mockResolvedValue(organizationSuccess(trace))
    const link=vi.spyOn(labRequestTraceApi,'link').mockResolvedValue(organizationFailure('http',409,'LAB_REQUEST_CONFLICT'))
    view()
    fireEvent.click(screen.getByRole('button',{name:'Trazabilidad y adjuntos'}))
    const input=await screen.findByLabelText('ID de la otra solicitud')
    await waitFor(()=>expect(input).toBeEnabled())
    fireEvent.change(input,{target:{value:target.requestId}})
    fireEvent.click(screen.getByRole('button',{name:'Consultar solicitud'}))
    const confirm=await screen.findByRole('button',{name:'Confirmar vínculo'})
    await waitFor(()=>expect(confirm).toBeEnabled())
    fireEvent.click(confirm)
    expect(await screen.findByRole('alert')).toHaveTextContent('La solicitud ha cambiado o ya no se puede editar.')
    expect(link).toHaveBeenCalledTimes(1)
    expect(link.mock.calls[0].slice(1,6)).toEqual([fixture.requestId,target.requestId,'related',version,version])
    expect(screen.getByText(/Target fixture/)).toBeVisible()
  })
})

it('renders attachment metadata from scoped trace; never offers link deletion or private URLs',async()=>{
  const attachment={id:'00000000-0000-0000-0000-000000000001',fileName:'fixture.pdf',contentType:'application/pdf',sizeBytes:1024,sourceVersion:version,expiresAt:'2026-12-27T00:00:00Z'}
  vi.spyOn(labRequestsApi,'get').mockResolvedValue(organizationSuccess(fixture))
  vi.spyOn(labRequestTraceApi,'read').mockResolvedValue(organizationSuccess({...trace,attachments:[attachment]}))
  const download=vi.spyOn(labRequestTraceApi,'download').mockResolvedValue(organizationFailure('http',403))
  view()
  fireEvent.click(screen.getByRole('button',{name:'Trazabilidad y adjuntos'}))
  expect(await screen.findByText('PDF · 1 KiB')).toBeVisible()
  expect(screen.queryByRole('button',{name:/Eliminar fixture.pdf|Vista previa de fixture.pdf/})).not.toBeInTheDocument()
  const button=screen.getByRole('button',{name:'Descargar fixture.pdf'})
  await waitFor(()=>expect(button).toBeEnabled())
  fireEvent.click(button)
  await waitFor(()=>expect(download).toHaveBeenCalledOnce())
  expect(download.mock.calls[0][0].organizationId).toBe(orgId)
  expect(download.mock.calls[0][1].id).toBe(attachment.id)
  expect(await screen.findByRole('alert')).toBeVisible()
})
