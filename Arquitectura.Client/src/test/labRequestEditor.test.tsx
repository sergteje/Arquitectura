import {act,cleanup,fireEvent,render,screen,waitFor} from '@testing-library/react'
import {QueryClient,QueryClientProvider} from '@tanstack/react-query'
import {afterEach,beforeEach,describe,expect,it,vi} from 'vitest'
import {OrganizationScopeContext,type OrganizationScope} from '@/components/organizations/organizationScope'
import {LabRequestEditor} from '@/components/requests/LabRequestEditor'
import {CustomSchemaEditor} from '@/components/requests/CustomSchemaEditor'
import {labRequestsApi,parseSchema,validateCustomValue,type CustomFieldDefinition,type CustomFieldSchema,type LabRequest} from '@/services/labRequestsApi'
import {organizationFailure,parseOrganizationId} from '@/services/organizationsApi'
import {useAuthStore,isCurrentSession} from '@/stores/authStore'
import {setUiLocale} from '@/lib/uiText'
const orgId=parseOrganizationId('9007199254740993')!;const id='9007199254740994';const version='0000000000000001';const grants=['requests.read','requests.write','requests.notes.read','requests.customFields.manage']
const field=(type:CustomFieldDefinition['type'],fieldId:string,required=true):CustomFieldDefinition=>({fieldId,label:type,type,required,options:type==='enum'?[{code:'a',label:'Option A'}]:[]})
const schema:CustomFieldSchema={schemaVersion:version,fields:[field('text','1'),field('decimal','2'),field('boolean','3'),field('date','4'),field('enum','5')]}
const record:LabRequest={organizationId:orgId,requestId:id,subject:'Initial',notes:'Note',state:'draft',version,createdAtUtc:'2026-12-26T00:00:00Z',updatedAtUtc:'2026-12-26T00:00:00Z',lines:[{lineNumber:1,text:'Line'}],customFields:{schemaVersion:version,values:[{fieldId:'1',value:'text value'},{fieldId:'2',value:'99999999999999.9999'},{fieldId:'3',value:false},{fieldId:'4',value:'2028-02-29'},{fieldId:'5',value:'a'}]}}
function fixture(permissions=grants){const controller=new AbortController();const epoch=useAuthStore.getState().sessionEpoch;const scope:OrganizationScope={organizationId:orgId,userId:7,sessionEpoch:epoch,revision:1,permissions,signal:controller.signal,isCurrent:()=>!controller.signal.aborted&&isCurrentSession(epoch),assertCurrent:()=>{if(!scope.isCurrent())throw new DOMException('Scope changed','AbortError')},invalidateAccess:vi.fn(()=>controller.abort())};return{scope,controller}}
function json(value:unknown,status=200){return new Response(JSON.stringify(value),{status,headers:{'Content-Type':'application/json'}})}
function view(scope:OrganizationScope,component:React.ReactNode){return render(<OrganizationScopeContext.Provider value={scope}><QueryClientProvider client={new QueryClient({defaultOptions:{queries:{retry:false}}})}>{component}</QueryClientProvider></OrganizationScopeContext.Provider>)}
beforeEach(()=>useAuthStore.getState().login({user:{id:7,email:'fixture@example.invalid',firstName:'Fixture',lastName:'User'},accessToken:'access-fixture',refreshToken:'refresh-fixture',expiresAt:new Date(Date.now()+3600000).toISOString()}))
afterEach(()=>{cleanup();vi.restoreAllMocks();useAuthStore.getState().logout();setUiLocale('es-ES')})

describe('typed custom value and scope Result contract',()=>{
  it('accepts exact decimal text and false, rejects overprecision, coercion, invalid calendar and codes',()=>{
    const decimal=field('decimal','1');expect(validateCustomValue(decimal,'99999999999999.9999')).toBe(true);expect(validateCustomValue(decimal,'100000000000000')).toBe(false);expect(validateCustomValue(decimal,'1.23456')).toBe(false);expect(validateCustomValue(decimal,'1,2')).toBe(false)
    expect(validateCustomValue(field('boolean','2'),false)).toBe(true);expect(validateCustomValue(field('boolean','2'),'false')).toBe(false);expect(validateCustomValue(field('date','3'),'2028-02-29')).toBe(true);expect(validateCustomValue(field('date','3'),'2027-02-29')).toBe(false);expect(validateCustomValue(field('enum','4'),'unknown')).toBe(false);expect(validateCustomValue(field('text','5',false),null)).toBe(true);expect(validateCustomValue(field('text','5'),null)).toBe(false)
  })
  it('rejects duplicate or malformed definitions and mismatched organization detail',async()=>{
    expect(parseSchema({...schema,fields:[schema.fields[0],schema.fields[0]]})).toBeNull()
    const {scope}=fixture();const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValue(json({...record,organizationId:'9007199254740995'}))
    expect(await labRequestsApi.get(scope,id,new AbortController().signal)).toEqual(organizationFailure('invalidResponse'))
    expect(String(fetch.mock.calls[0][0])).toContain(`/api/organizations/${orgId}/lab-requests/${id}`)
  })
  it('a stale response cannot complete after scope loss',async()=>{
    const {scope,controller}=fixture();const deferred=Promise.withResolvers<Response>();const fetch=vi.spyOn(globalThis,'fetch').mockReturnValue(deferred.promise)
    const promise=labRequestsApi.get(scope,id,new AbortController().signal);await waitFor(()=>expect(fetch).toHaveBeenCalled());controller.abort();deferred.resolve(json(record));await expect(promise).rejects.toMatchObject({name:'AbortError'});expect(fetch.mock.calls[0][1]?.signal?.aborted).toBe(true)
  })
  it('returns a stale schema conflict as a typed Result instead of throwing',async()=>{
    const {scope}=fixture();vi.spyOn(globalThis,'fetch').mockResolvedValue(json({code:'LAB_CUSTOM_FIELD_SCHEMA_CONFLICT'},409));expect(await labRequestsApi.save(scope,id,{subject:'Subject',notes:null,lines:['Line'],version},new AbortController().signal)).toEqual(organizationFailure('http',409,'LAB_CUSTOM_FIELD_SCHEMA_CONFLICT'))
  })
})
describe('real detail editor UI state',()=>{
  it('loads actual exact request+schema, tracks dirtiness, sends values and both version tokens on explicit save',async()=>{
    const {scope}=fixture();const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValueOnce(json(record)).mockResolvedValueOnce(json(schema)).mockResolvedValueOnce(json({...record,subject:'Updated'}));const success=vi.fn(),status=vi.fn()
    view(scope,<LabRequestEditor id={id} onCancel={vi.fn()} onSuccess={success} onStatusChange={status}/>)
    expect(await screen.findByLabelText('Asunto')).toHaveValue('Initial');expect(screen.getByLabelText('decimal *')).toHaveValue('99999999999999.9999');expect(screen.getByLabelText('boolean *')).toHaveValue('false')
    fireEvent.change(screen.getByLabelText('Asunto'),{target:{value:'Updated'}});fireEvent.change(screen.getByLabelText('decimal *'),{target:{value:'12345678901234.5000'}});expect(status).toHaveBeenLastCalledWith({dirty:true,saving:false})
    expect(fetch).toHaveBeenCalledTimes(2);fireEvent.click(screen.getByRole('button',{name:'Guardar',exact:true}));await waitFor(()=>expect(success).toHaveBeenCalledTimes(1))
    expect(JSON.parse(String(fetch.mock.calls[2][1]?.body))).toEqual({subject:'Updated',notes:'Note',lines:['Line'],version,customFields:{schemaVersion:version,values:[{fieldId:'1',value:'text value'},{fieldId:'2',value:'12345678901234.5000'},{fieldId:'3',value:false},{fieldId:'4',value:'2028-02-29'},{fieldId:'5',value:'a'}]}})
  })
  it('associates validation and exact decimal guidance, updates language without losing the draft',async()=>{
    const {scope}=fixture();const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValueOnce(json(record)).mockResolvedValueOnce(json(schema))
    view(scope,<LabRequestEditor id={id} onCancel={vi.fn()} onSuccess={vi.fn()} onStatusChange={vi.fn()}/>)
    const subject=await screen.findByLabelText('Asunto')
    const amount=screen.getByLabelText('decimal *')
    expect(amount).toBeRequired()
    expect(amount).toHaveAccessibleDescription('Usa punto decimal y hasta cuatro decimales.')
    fireEvent.change(subject,{target:{value:''}})
    fireEvent.change(amount,{target:{value:'12345678901234.12345'}})
    fireEvent.click(screen.getByRole('button',{name:'Guardar',exact:true}))
    expect(fetch).toHaveBeenCalledTimes(2)
    expect(subject).toHaveAttribute('aria-invalid','true')
    expect(subject).toHaveAccessibleDescription(/.+/)
    expect(amount).toHaveAccessibleDescription('Usa punto decimal y hasta cuatro decimales. El valor no cumple la configuración del campo.')
    act(()=>setUiLocale('en-US'))
    expect(screen.getByLabelText('Subject')).toBe(subject)
    expect(amount).toHaveValue('12345678901234.12345')
    expect(amount).toHaveAccessibleDescription(/decimal/i)
    fireEvent.change(amount,{target:{value:'12345678901234.1234'}})
    expect(amount).toHaveAttribute('aria-invalid','false')
    expect(amount).not.toHaveAttribute('aria-describedby', expect.stringContaining('-error'))
  })
  it('does not expose Notes or schema or write actions for own-only membership',async()=>{
    const {scope}=fixture(['requests.read.own']);const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValueOnce(json({...record,notes:null,customFields:undefined}))
    view(scope,<LabRequestEditor id={id} onCancel={vi.fn()} onSuccess={vi.fn()} onStatusChange={vi.fn()}/>);expect(await screen.findByLabelText('Asunto')).toBeDisabled();expect(screen.queryByLabelText('Notas')).not.toBeInTheDocument();expect(screen.queryByText('Campos personalizados')).not.toBeInTheDocument();expect(screen.queryByRole('button',{name:'Guardar'})).not.toBeInTheDocument();expect(fetch).toHaveBeenCalledTimes(1)
  })
  it('keeps unsaved draft on conflict and localizes the stable code without server text',async()=>{
    const {scope}=fixture();vi.spyOn(globalThis,'fetch').mockResolvedValueOnce(json(record)).mockResolvedValueOnce(json(schema)).mockResolvedValueOnce(json({code:'LAB_CUSTOM_FIELD_SCHEMA_CONFLICT',detail:'internal secret'},409));const success=vi.fn()
    view(scope,<LabRequestEditor id={id} onCancel={vi.fn()} onSuccess={success} onStatusChange={vi.fn()}/>);fireEvent.change(await screen.findByLabelText('Asunto'),{target:{value:'My draft'}});fireEvent.click(screen.getByRole('button',{name:'Guardar'}));expect(await screen.findByText(/La configuración de campos cambió o entra/)).toBeVisible();expect(screen.getByLabelText('Asunto')).toHaveValue('My draft');expect(screen.queryByText('internal secret')).not.toBeInTheDocument();expect(success).not.toHaveBeenCalled();act(()=>setUiLocale('en-US'));expect(screen.getByText(/Field configuration changed or conflicts/)).toBeVisible();expect(screen.getByLabelText('Subject')).toHaveValue('My draft')
  })
  it('rejects a stale schema pair instead of rendering editable values',async()=>{
    const {scope}=fixture();vi.spyOn(globalThis,'fetch').mockResolvedValueOnce(json(record)).mockResolvedValueOnce(json({...schema,schemaVersion:'0000000000000002'}));view(scope,<LabRequestEditor id={id} onCancel={vi.fn()} onSuccess={vi.fn()} onStatusChange={vi.fn()}/>);expect(await screen.findByText(/configuración de campos cambió mientras/)).toBeVisible();expect(screen.queryByLabelText('Asunto')).not.toBeInTheDocument()
  })
  it('fails closed if an active schema lacks its detail values projection',async()=>{
    const {scope}=fixture();vi.spyOn(globalThis,'fetch').mockResolvedValueOnce(json({...record,customFields:undefined})).mockResolvedValueOnce(json(schema));view(scope,<LabRequestEditor id={id} onCancel={vi.fn()} onSuccess={vi.fn()} onStatusChange={vi.fn()}/>);expect(await screen.findByText(/configuración de campos cambió mientras/)).toBeVisible();expect(screen.queryByLabelText('Asunto')).not.toBeInTheDocument()
  })
  it('does not blindly retry an unconfirmed create',async()=>{
    const {scope}=fixture();const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValueOnce(json({schemaVersion:version,fields:[]})).mockRejectedValueOnce(new Error('network'));view(scope,<LabRequestEditor id={null} onCancel={vi.fn()} onSuccess={vi.fn()} onStatusChange={vi.fn()}/>);fireEvent.change(await screen.findByLabelText('Asunto'),{target:{value:'New'}});fireEvent.change(screen.getByLabelText('Línea 1'),{target:{value:'New line'}});fireEvent.click(screen.getByRole('button',{name:'Guardar'}));expect(await screen.findByText(/No se ha podido confirmar/)).toBeVisible();expect(screen.getByRole('button',{name:'Guardar'})).toBeDisabled();expect(fetch).toHaveBeenCalledTimes(2)
  })
  it('explicit schema admin creation sends typed option definitions and version; codes are immutable later',async()=>{
    const {scope}=fixture();const fetch=vi.spyOn(globalThis,'fetch').mockResolvedValueOnce(json({schemaVersion:version,fields:[]})).mockResolvedValueOnce(json({schemaVersion:'0000000000000002',fieldId:'9007199254740995'},201));const success=vi.fn()
    view(scope,<CustomSchemaEditor onCancel={vi.fn()} onSuccess={success} onStatusChange={vi.fn()} requestLeave={action=>action()}/>);fireEvent.change(await screen.findByLabelText('Etiqueta del campo'),{target:{value:'Classification'}});fireEvent.change(screen.getByLabelText('Tipo del campo'),{target:{value:'enum'}});fireEvent.click(screen.getByRole('button',{name:'Añadir opción'}));fireEvent.change(screen.getByLabelText('Código de opción 1'),{target:{value:'test'}});fireEvent.change(screen.getByLabelText('Etiqueta de opción 1'),{target:{value:'Test'}});fireEvent.click(screen.getByRole('button',{name:'Guardar'}));await waitFor(()=>expect(success).toHaveBeenCalled());expect(JSON.parse(String(fetch.mock.calls[1][1]?.body))).toEqual({schemaVersion:version,label:'Classification',type:'enum',required:false,isActive:true,options:[{code:'test',label:'Test'}]})
  })
})
