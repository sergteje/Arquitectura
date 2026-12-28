import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { RecordComboboxField, type RecordOption } from '@/components/ui/record-combobox'
import { RemoteRecordCombobox } from '@/components/common/RemoteRecordCombobox'
import type { LookupRequest, LookupPage } from '@/components/common/RemoteRecordLookup'
import { SessionQueryProvider } from '@/components/SessionQueryProvider'
import { useAuthStore } from '@/stores/authStore'
import { setUiLocale } from '@/lib/uiText'

const first = {id:'9007199254740993', label:'Material A', code:'MAT-01'}
const second = {id:'9007199254740995', label:'Service B', code:'SER-02'}
const third = {id:'9007199254740997', label:'Locked item', disabled:true}
const groups = [{label:'Materials',items:[first]},{label:'Services',items:[second,third]}]
function Local({multiple=false,disabled=false,readOnly=false,initial=[] as RecordOption[],required=false}:{
  multiple?:boolean;disabled?:boolean;readOnly?:boolean;initial?:RecordOption[];required?:boolean
}) {
  const [value,setValue] = useState(initial)
  return <form data-testid="form"><RecordComboboxField label="Record" groups={groups} value={value}
    onValueChange={setValue} multiple={multiple} disabled={disabled} readOnly={readOnly} name="record"
    required={required} error={required&&value.length===0?'Missing record':undefined}/></form>
}
function login(id=1) {
  useAuthStore.getState().login({user:{id,email:'fixture@example.invalid',firstName:'Fixture',lastName:'User'},
    accessToken:'fixture-access-'+id,refreshToken:'fixture-refresh-'+id,expiresAt:new Date(Date.now()+3600000).toISOString()})
}
function remote(loadPage:(request:LookupRequest)=>Promise<LookupPage<RecordOption>>,scopeKey='A') {
  return <SessionQueryProvider><form data-testid="form"><RemoteRecordCombobox sourceKey="fixture" scopeKey={scopeKey}
    label="Remote record" name="record" multiple loadPage={loadPage}/></form></SessionQueryProvider>
}
async function results(user:ReturnType<typeof userEvent.setup>,label='Record') {
  const input = screen.getByRole('combobox',{name:label})
  await user.click(input)
  await user.keyboard('{ArrowDown}')
  await screen.findByRole('listbox')
  return input
}
function values() { return new FormData(screen.getByTestId('form') as HTMLFormElement).getAll('record') }
afterEach(()=>{cleanup();useAuthStore.getState().logout();setUiLocale('es-ES')})

describe('record combobox fields',()=>{
  it('searches by secondary code across groups, submits exact single ID and labels validation',async()=>{
    setUiLocale('en-US')
    const user=userEvent.setup()
    render(<Local required/>)
    const input=screen.getByRole('combobox',{name:'Record'})
    expect(input).toHaveAttribute('aria-invalid','true')
    expect(input).toHaveAccessibleDescription('Missing record')
    await user.click(input)
    await user.type(input,'MAT-01')
    expect(await screen.findByRole('option',{name:/Material A/})).toBeVisible()
    expect(screen.queryByRole('option',{name:/Service B/})).not.toBeInTheDocument()
    await user.keyboard('{ArrowDown}{Enter}')
    expect(values()).toEqual([first.id])
    expect(input).toHaveValue(first.label)
    expect(input).toHaveAttribute('aria-invalid','false')
  })

  it('keeps multiple selections when filtering, supports removing/clearing chips and exact native values',async()=>{
    setUiLocale('en-US')
    const user=userEvent.setup()
    render(<Local multiple/>)
    const input=await results(user)
    await user.click(await screen.findByRole('option',{name:/Material A/}))
    await user.type(input,'SER-02')
    await user.click(await screen.findByRole('option',{name:/Service B/}))
    expect(values()).toEqual([first.id,second.id])
    expect(screen.getByRole('button',{name:'Remove Material A'})).toBeVisible()
    await user.click(screen.getByRole('button',{name:'Remove Material A'}))
    expect(values()).toEqual([second.id])
    await user.click(screen.getByRole('button',{name:'Clear selection'}))
    expect(values().filter(Boolean)).toEqual([])
  })

  it('disabled/read-only and disabled options cannot change the selected record',async()=>{
    setUiLocale('en-US')
    const user=userEvent.setup()
    const {rerender}=render(<Local multiple initial={[first]} disabled/>)
    expect(screen.getByRole('combobox',{name:'Record'})).toBeDisabled()
    expect(values()).toEqual([])
    rerender(<Local multiple initial={[first]} readOnly/>)
    expect(screen.getByRole('combobox',{name:'Record'})).toHaveAttribute('readonly')
    expect(screen.queryByRole('button',{name:'Remove Material A'})).not.toBeInTheDocument()
    expect(values()).toEqual([first.id])
    rerender(<Local multiple initial={[first]}/>)
    await results(user)
    expect(screen.getByRole('option',{name:/Locked item/})).toHaveAttribute('aria-disabled','true')
    expect(values()).toEqual([first.id])
  })

  it('remote keeps selected IDs across pages, discards old scope and does not leak selected form values',async()=>{
    setUiLocale('en-US');login()
    const user=userEvent.setup()
    const load=vi.fn(async ({page}:LookupRequest)=>({items:[page===1?first:second],hasNextPage:page===1}))
    const view=render(remote(load))
    const input=await results(user,'Remote record')
    await user.click(await screen.findByRole('option',{name:/Material A/}))
    expect(values()).toEqual([first.id])
    await user.keyboard('{Escape}')
    await user.click(screen.getByRole('button',{name:'Next'}))
    await user.click(input)
    await user.keyboard('{ArrowDown}')
    await user.click(await screen.findByRole('option',{name:/Service B/}))
    expect(values()).toEqual([first.id,second.id])
    view.rerender(remote(load,'B'))
    expect(values().filter(Boolean)).toEqual([])
    expect(screen.queryByRole('button',{name:'Remove Material A'})).not.toBeInTheDocument()
    expect(screen.queryByRole('button',{name:'Remove Service B'})).not.toBeInTheDocument()
    const nextInput=await results(user,'Remote record')
    await user.click(await screen.findByRole('option',{name:/Material A/}))
    expect(values()).toEqual([first.id])
    await user.keyboard('{Escape}')
    expect(nextInput).toBeVisible()
    act(()=>login(2))
    expect(values().filter(Boolean)).toEqual([])
    expect(screen.queryByRole('button',{name:'Remove Material A'})).not.toBeInTheDocument()
  })

  it('aborts old remote search and never offers obsolete records',async()=>{
    setUiLocale('en-US');login()
    const old=Promise.withResolvers<LookupPage<RecordOption>>()
    const load=vi.fn(({search}:LookupRequest)=>search===''?old.promise:Promise.resolve({items:[second],hasNextPage:false}))
    render(remote(load))
    await waitFor(()=>expect(load).toHaveBeenCalledTimes(1))
    const input=screen.getByRole('combobox',{name:'Remote record'})
    fireEvent.change(input,{target:{value:'new'}})
    await waitFor(()=>expect(load).toHaveBeenCalledTimes(2))
    expect(load.mock.calls[0][0].signal.aborted).toBe(true)
    await act(async()=>old.resolve({items:[first],hasNextPage:false}))
    fireEvent.keyDown(input,{key:'ArrowDown'})
    expect(await screen.findByRole('option',{name:/Service B/})).toBeVisible()
    expect(screen.queryByRole('option',{name:/Material A/})).not.toBeInTheDocument()
  })

  it('exposes retry and rejects invalid duplicate remote IDs',async()=>{
    setUiLocale('en-US');login()
    const load=vi.fn< (request:LookupRequest)=>Promise<LookupPage<RecordOption>> >()
      .mockResolvedValueOnce({items:[first,{...first,label:'Duplicate'}],hasNextPage:false})
      .mockResolvedValueOnce({items:[],hasNextPage:false})
    render(remote(load))
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load records')
    fireEvent.click(screen.getByRole('button',{name:'Retry'}))
    expect(await screen.findByText('No records found.')).toBeVisible()
  })
  it('preserves the typed remote query and page across dismiss and retries the failed window',async()=>{
    setUiLocale('en-US');login()
    let unavailable=true
    const load=vi.fn(async ({search,page}:LookupRequest)=>{
      if(search==='new'&&page===2&&unavailable)throw new Error('Temporary error')
      return {items:[page===1?second:first],hasNextPage:page===1}
    })
    const user=userEvent.setup()
    render(remote(load))
    const input=screen.getByRole('combobox',{name:'Remote record'})
    await user.click(input)
    await user.type(input,'new')
    await waitFor(()=>expect(load.mock.calls.at(-1)?.[0].search).toBe('new'))
    expect(await screen.findByRole('option',{name:/Service B/})).toBeVisible()
    await user.keyboard('{Escape}')
    expect(input).toHaveValue('new')
    await user.click(screen.getByRole('button',{name:'Next'}))
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load records')
    expect(input).toHaveValue('new')
    expect(load.mock.calls.at(-1)?.[0]).toMatchObject({search:'new',page:2})
    expect(screen.queryByRole('option',{name:/Service B/})).not.toBeInTheDocument()
    unavailable=false
    await user.click(screen.getByRole('button',{name:'Retry'}))
    await waitFor(()=>expect(screen.queryByRole('alert')).not.toBeInTheDocument())
    expect(load.mock.calls.at(-1)?.[0]).toMatchObject({search:'new',page:2})
    await user.click(input)
    await user.keyboard('{ArrowDown}')
    const option=await screen.findByRole('option',{name:/Material A/})
    expect(screen.queryByRole('option',{name:/Service B/})).not.toBeInTheDocument()
    await user.click(option)
    expect(values()).toEqual([first.id])
    await user.clear(input)
    await user.type(input,'another')
    await user.keyboard('{Escape}')
    expect(input).toHaveValue('another')
    await user.click(screen.getByRole('button',{name:'Clear selection'}))
    expect(values().filter(Boolean)).toEqual([])
    expect(input).toHaveValue('')
  })

})
