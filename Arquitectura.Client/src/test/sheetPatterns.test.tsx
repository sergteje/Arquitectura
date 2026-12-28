import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { createMemoryRouter, Outlet, RouterProvider } from 'react-router-dom'
import { FormLeaveConfirmation, useFormLeaveGuard, type FormStatus } from '@/components/common'
import { SheetExamples } from '@/modules/laboratory/features/component-suite/SheetExamples'
import { SectionDisclosure } from '@/shared/ui/sectionDisclosure'
import { setUiLocale } from '@/lib/uiText'

afterEach(() => { cleanup(); vi.restoreAllMocks(); setUiLocale('es-ES') })

function GuardHarness() {
  const clean = { dirty: false, saving: false }
  const [status, onStatusChange] = useState<FormStatus>(clean)
  const guard = useFormLeaveGuard(status)
  return <>
    <Outlet context={{ onStatusChange, requestLeave: guard.requestLeave, clearLeave: guard.cancelLeave,
      afterSave: (action: () => void) => { onStatusChange(clean); guard.cancelLeave(); action() } }}/>
    <FormLeaveConfirmation guard={guard} isDark={false}/>
  </>
}

describe('sheet and internal record sections', () => {
  it('uses the single router guard for dirty sheet navigation and preserves the local draft', async () => {
    setUiLocale('es-ES')
    const noNetwork = vi.spyOn(globalThis, 'fetch').mockRejectedValue(new Error('Unexpected request'))
    const router = createMemoryRouter([{ path: '/', element: <GuardHarness/>, children: [
      { path: 'sheet', element: <SheetExamples/> }, { index: true, element: <h1>Home</h1> },
    ]}], { initialEntries: ['/sheet'] })
    render(<RouterProvider router={router}/>)
    fireEvent.click(screen.getByRole('button', { name: 'Abrir ficha lateral' }))
    const sheet = await screen.findByRole('dialog', { name: 'Ficha de ejemplo' })
    fireEvent.change(within(sheet).getByLabelText('Asunto de ficha'), { target: { value: 'DRAFT' } })
    await act(() => router.navigate('/'))
    fireEvent.click(await screen.findByRole('button', { name: 'Seguir editando' }))
    expect(within(sheet).getByLabelText('Asunto de ficha')).toHaveValue('DRAFT')
    expect(router.state.location.pathname).toBe('/sheet')
    await act(() => router.navigate('/'))
    fireEvent.click(await screen.findByRole('button', { name: 'Descartar cambios' }))
    await waitFor(() => expect(router.state.location.pathname).toBe('/'))
    expect(await screen.findByRole('heading', { name: 'Home' })).toBeVisible()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(noNetwork).not.toHaveBeenCalled()
  })

  it('blocks Escape while dirty, preserves the draft on cancel, and restores trigger focus on discard or save', async () => {
    const user = userEvent.setup()
    const router = createMemoryRouter([{ path: '/', element: <GuardHarness/>, children: [
      { index: true, element: <SheetExamples/> },
    ]}])
    render(<RouterProvider router={router}/>)
    const trigger = screen.getByRole('button', { name: 'Abrir ficha lateral' })
    await user.click(trigger)
    const sheet = await screen.findByRole('dialog', { name: 'Ficha de ejemplo' })
    const subject = within(sheet).getByLabelText('Asunto de ficha')
    await user.clear(subject)
    await user.type(subject, 'DRAFT')
    await user.keyboard('{Escape}')
    await user.click(await screen.findByRole('button', { name: 'Seguir editando' }))
    expect(subject).toHaveValue('DRAFT')
    await user.keyboard('{Escape}')
    await user.click(await screen.findByRole('button', { name: 'Descartar cambios' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    await waitFor(() => expect(trigger).toHaveFocus())
    await user.click(trigger)
    const next = await screen.findByRole('dialog', { name: 'Ficha de ejemplo' })
    const value = within(next).getByLabelText('Asunto de ficha')
    expect(value).toHaveValue('DEMO-397')
    await user.clear(value)
    await user.type(value, 'SAVED')
    await user.click(within(next).getByRole('button', { name: 'Guardar ficha local' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(screen.getByText('Valor guardado: SAVED')).toBeVisible()
    await waitFor(() => expect(trigger).toHaveFocus())
  })

  it('controlled disclosure never mounts protected detail when closed and does not invent state', () => {
    const changed = vi.fn()
    const { rerender } = render(<SectionDisclosure title="Details" open={false} onOpenChange={changed}><p>Detail payload</p></SectionDisclosure>)
    const button = screen.getByRole('button', { name: 'Details' })
    expect(button).toHaveAttribute('aria-expanded', 'false')
    expect(screen.queryByText('Detail payload')).not.toBeInTheDocument()
    fireEvent.click(button)
    expect(changed).toHaveBeenCalledWith(true)
    expect(screen.queryByText('Detail payload')).not.toBeInTheDocument()
    rerender(<SectionDisclosure title="Details" open onOpenChange={changed}><p>Detail payload</p></SectionDisclosure>)
    expect(button).toHaveAttribute('aria-expanded', 'true')
    expect(document.getElementById(button.getAttribute('aria-controls')!)).toContainElement(screen.getByText('Detail payload'))
    rerender(<SectionDisclosure title="Details" open disabled onOpenChange={changed}><p>Detail payload</p></SectionDisclosure>)
    expect(button).toBeDisabled()
    fireEvent.click(button)
    expect(changed).toHaveBeenCalledTimes(1)
  })
})
