import { cleanup, fireEvent, render, screen, within, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { FormActions } from '@/shared/ui/formActions'
import { RecordTabs } from '@/shared/ui/recordTabs'
import { CompositeExamples } from '@/modules/laboratory/features/component-suite/CompositeExamples'
import { SessionQueryProvider } from '@/components/SessionQueryProvider'
import { useAuthStore } from '@/stores/authStore'
import { setUiLocale } from '@/lib/uiText'

afterEach(() => { cleanup(); vi.restoreAllMocks(); useAuthStore.getState().logout() })

describe('composite UI patterns', () => {
  it('form actions issue native submit only when permitted and keep secondary independent', () => {
    const submit = vi.fn()
    const secondary = vi.fn()
    const view = (pending: boolean, readOnly: boolean) => <form onSubmit={event => {event.preventDefault();submit()}}>
      <FormActions secondaryLabel="Close" onSecondary={secondary} secondaryDisabled={pending}
        primary={readOnly ? undefined : {label:'Save',pending}}/>
    </form>
    const {rerender} = render(view(false,false))
    fireEvent.click(screen.getByRole('button',{name:'Close'}))
    expect(secondary).toHaveBeenCalledTimes(1)
    expect(submit).not.toHaveBeenCalled()
    fireEvent.click(screen.getByRole('button',{name:'Save'}))
    expect(submit).toHaveBeenCalledTimes(1)
    rerender(view(true,false))
    expect(screen.getByRole('button',{name:'Save'})).toHaveAttribute('aria-busy','true')
    expect(screen.getByRole('button',{name:'Save'})).toBeDisabled()
    expect(screen.getByRole('button',{name:'Close'})).toBeDisabled()
    rerender(view(false,true))
    expect(screen.queryByRole('button',{name:'Save'})).not.toBeInTheDocument()
    expect(screen.getByRole('button',{name:'Close'})).toBeEnabled()
  })
  it('record navigation preserves exact string IDs and leaves selection and close state controlled', () => {
    const ids = ['9007199254740993','9007199254740995']
    const open = vi.fn()
    const close = vi.fn()
    const {rerender} = render(<RecordTabs label="Records" records={ids} active={ids[0]} recordLabel={id=>id} onOpen={open}
      closeLabel={id=>'Close '+id} onClose={close}/>)
    const first = screen.getByRole('button',{name:ids[0]})
    expect(first).toHaveAttribute('aria-current','page')
    fireEvent.click(screen.getByRole('button',{name:ids[1]}))
    expect(open).toHaveBeenCalledWith(ids[1])
    expect(first).toHaveAttribute('aria-current','page')
    fireEvent.click(screen.getByRole('button',{name:'Close '+ids[1]}))
    expect(close).toHaveBeenCalledWith(ids[1])
    expect(screen.getByRole('button',{name:ids[1]})).toBeInTheDocument()
    rerender(<RecordTabs label="Records" records={ids} active={ids[1]} recordLabel={id=>id} onOpen={open}/>)
    expect(screen.getByRole('button',{name:ids[1]})).toHaveAttribute('aria-current','page')
    expect(screen.queryByRole('button',{name:'Close '+ids[1]})).not.toBeInTheDocument()
  })
  it('suite lookup and form examples are local and never call fetch', async () => {
    setUiLocale('es-ES')
    useAuthStore.getState().login({user:{id:1,email:'fixture@example.invalid',firstName:'Fixture',lastName:'User'},accessToken:'test-access',refreshToken:'test-refresh',expiresAt:new Date(Date.now()+3600000).toISOString()})
    const fetch = vi.spyOn(globalThis,'fetch').mockRejectedValue(new Error('Unexpected network request'))
    render(<SessionQueryProvider><CompositeExamples/></SessionQueryProvider>)
    const list = screen.getByRole('list')
    await waitFor(() => expect(within(list).getByRole('button',{name:'Solicitud #9007199254740993'})).toBeVisible())
    fireEvent.change(screen.getByRole('searchbox'),{target:{value:'9007199254740997'}})
    fireEvent.click(await within(list).findByRole('button',{name:'Solicitud #9007199254740997'}))
    expect(within(screen.getByRole('navigation',{name:'Documentos abiertos'})).getByRole('button',{name:'Solicitud #9007199254740997'})).toHaveAttribute('aria-current','page')
    fireEvent.click(screen.getByRole('button',{name:'Validar ejemplo'}))
    expect(screen.getByText('Ejemplo validado')).toBeVisible()
    expect(fetch).not.toHaveBeenCalled()
  })

})
