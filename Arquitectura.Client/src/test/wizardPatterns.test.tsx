import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { createMemoryRouter, Outlet, RouterProvider } from 'react-router-dom'
import { FormLeaveConfirmation, useFormLeaveGuard, type FormStatus } from '@/components/common'
import { WizardExamples } from '@/modules/laboratory/features/component-suite/WizardExamples'
import { WizardProgress } from '@/shared/ui/wizardProgress'
import { setUiLocale } from '@/lib/uiText'

afterEach(() => { cleanup(); vi.restoreAllMocks(); setUiLocale('es-ES') })
const clean = { dirty: false, saving: false }
function GuardHarness() {
  const [status, onStatusChange] = useState<FormStatus>(clean)
  const guard = useFormLeaveGuard(status)
  return <>
    <Outlet context={{ onStatusChange, requestLeave: guard.requestLeave, clearLeave: guard.cancelLeave,
      afterSave: (action: () => void) => { onStatusChange(clean); guard.cancelLeave(); action() } }}/>
    <FormLeaveConfirmation guard={guard} isDark={false}/>
  </>
}
function mount() {
  const router = createMemoryRouter([{ path: '/', element: <GuardHarness/>, children: [
    { path: 'wizard', element: <WizardExamples/> }, { index: true, element: <h1>Home</h1> },
  ]}], { initialEntries: ['/wizard'] })
  render(<RouterProvider router={router}/>)
  return router
}

const dialog = () => screen.getByRole('dialog', { name: 'Preparación de importación de ejemplo' })
const next = () => within(dialog()).getByRole('button', { name: 'Siguiente' })
const previous = () => within(dialog()).getByRole('button', { name: 'Anterior' })
const assertStep = (step: number, label: string) => {
  expect(within(dialog()).getByRole('heading', { name: label })).toHaveFocus()
  expect(within(dialog()).getByText(`Paso ${step} de 5: ${label}`)).toHaveAttribute('role', 'status')
  expect(within(dialog()).getByRole('list', { name: 'Pasos del asistente' }).querySelector('[aria-current="step"]')).toHaveTextContent(label)
}

async function toMapping(user: ReturnType<typeof userEvent.setup>) {
  await user.selectOptions(within(dialog()).getByLabelText('Origen ficticio'), 'materials')
  await user.click(next())
  await user.click(within(dialog()).getByRole('checkbox', { name: 'He revisado la validación de las filas' }))
  await user.click(next())
}

describe('controlled wizard progress and local import', () => {
  it('renders only the caller-selected step; progress state is not interactive', () => {
    const steps = [{ id: 'a', label: 'One' }, { id: 'b', label: 'Two' }, { id: 'c', label: 'Three' }]
    const { rerender } = render(<WizardProgress steps={steps} activeId="b" label="Progress"/>)
    expect(screen.getByRole('list', { name: 'Progress' }).querySelector('[aria-current="step"]')).toHaveTextContent('Two')
    expect(screen.getByText('Completado')).toBeVisible()
    expect(screen.getByRole('status')).toHaveTextContent('Paso 2 de 3: Two')
    expect(screen.queryByRole('button')).not.toBeInTheDocument()
    rerender(<WizardProgress steps={steps} activeId="a" label="Progress"/>)
    expect(screen.getByRole('status')).toHaveTextContent('Paso 1 de 3: One')
    expect(screen.queryByText('Completado')).not.toBeInTheDocument()
  })

  it('validates every step, preserves draft going back, retries once and cleans the shell guard without network', async () => {
    const user = userEvent.setup()
    const network = vi.spyOn(globalThis, 'fetch').mockRejectedValue(new Error('Unexpected request'))
    const router = mount()
    const open = screen.getByRole('button', { name: 'Abrir asistente de importación' })
    await user.click(open)
    assertStep(1, 'Selección')
    await user.click(next())
    const source = within(dialog()).getByLabelText('Origen ficticio')
    expect(source).toHaveFocus()
    expect(source).toHaveAttribute('aria-invalid', 'true')
    await user.selectOptions(source, 'invalid')
    await user.click(next())
    expect(within(dialog()).getByRole('alert')).toHaveTextContent('1 de 3 filas ficticias no son válidas.')
    expect(next()).toBeDisabled()
    fireEvent.submit(next().closest('form')!)
    assertStep(2, 'Validación')
    await user.click(previous())
    await user.selectOptions(within(dialog()).getByLabelText('Origen ficticio'), 'materials')
    await user.click(next())
    assertStep(2, 'Validación')
    expect(within(dialog()).getByText('3 filas ficticias superan la validación.')).toBeVisible()
    await user.click(next())
    const acknowledged = within(dialog()).getByRole('checkbox', { name: 'He revisado la validación de las filas' })
    expect(acknowledged).toHaveFocus()
    expect(acknowledged).toHaveAttribute('aria-invalid', 'true')
    await user.click(acknowledged)
    await user.click(next())
    assertStep(3, 'Mapeo')
    const reference = within(dialog()).getByLabelText('Columna de referencia')
    const amount = within(dialog()).getByLabelText('Columna de importe')
    await user.selectOptions(reference, 'amount')
    await user.click(next())
    expect(reference).toHaveFocus()
    await user.selectOptions(reference, 'code')
    await user.selectOptions(amount, 'code')
    await user.click(next())
    expect(amount).toHaveFocus()
    await user.selectOptions(amount, 'amount')
    await user.click(next())
    assertStep(4, 'Revisión')
    expect(within(dialog()).getByText('DEMO-materiales.csv')).toBeVisible()
    await user.click(previous())
    expect(within(dialog()).getByLabelText('Columna de referencia')).toHaveValue('code')
    expect(within(dialog()).getByLabelText('Columna de importe')).toHaveValue('amount')
    await user.click(next())
    await user.click(within(dialog()).getByRole('button', { name: 'Confirmar operación local' }))
    const confirm = within(dialog()).getByRole('checkbox', { name: 'Confirmo el origen, las filas y el mapeo de ejemplo' })
    expect(confirm).toHaveFocus()
    await user.click(confirm)
    await user.click(within(dialog()).getByRole('checkbox', { name: 'Simular un fallo recuperable en el primer intento' }))
    const submit = within(dialog()).getByRole('button', { name: 'Confirmar operación local' })
    // Two synchronous form submissions cannot start two operations.
    const form = submit.closest('form')!
    fireEvent.submit(form); fireEvent.submit(form)
    const pending = await within(dialog()).findByRole('button', { name: 'Procesando ejemplo…' })
    expect(pending).toBeDisabled()
    expect(within(dialog()).getByRole('button', { name: 'Cancelar' })).toBeDisabled()
    await act(() => router.navigate('/'))
    expect(router.state.location.pathname).toBe('/wizard')
    const retry = await within(dialog()).findByRole('button', { name: 'Reintentar' }, { timeout: 2500 })
    expect(retry).toHaveFocus()
    expect(confirm).toBeChecked()
    expect(within(dialog()).getByRole('alert')).toHaveTextContent('Los datos se conservan')
    await user.click(retry)
    expect(await within(dialog()).findByText('Operación ficticia completada: 3 filas preparadas.', {}, { timeout: 2500 })).toBeVisible()
    assertStep(5, 'Resultado')
    await user.click(within(dialog()).getByRole('button', { name: 'Finalizar asistente' }))
    await waitFor(() => expect(open).toHaveFocus())
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    await act(() => router.navigate('/'))
    expect(screen.getByRole('heading', { name: 'Home' })).toBeVisible()
    expect(network).not.toHaveBeenCalled()
  }, 15_000)

  it('uses the single leave guard for Escape and navigation and invalidates derived data only when source changes', async () => {
    const user = userEvent.setup()
    const router = mount()
    const open = screen.getByRole('button', { name: 'Abrir asistente de importación' })
    await user.click(open)
    await toMapping(user)
    await user.selectOptions(within(dialog()).getByLabelText('Columna de referencia'), 'description')
    await user.keyboard('{Escape}')
    await user.click(await screen.findByRole('button', { name: 'Seguir editando' }))
    expect(within(dialog()).getByLabelText('Columna de referencia')).toHaveValue('description')
    await user.click(previous()); await user.click(previous())
    await user.selectOptions(within(dialog()).getByLabelText('Origen ficticio'), 'services')
    await user.click(next())
    const check = within(dialog()).getByRole('checkbox', { name: 'He revisado la validación de las filas' })
    expect(check).not.toBeChecked()
    expect(within(dialog()).getByText('2 filas ficticias superan la validación.')).toBeVisible()
    await user.click(check); await user.click(next())
    expect(within(dialog()).getByLabelText('Columna de referencia')).toHaveValue('')
    await act(() => setUiLocale('en-US'))
    expect(screen.getByRole('dialog', { name: 'Example import preparation' })).toBeVisible()
    expect(screen.getByText('Step 3 of 5: Mapping')).toBeVisible()
    await act(() => setUiLocale('es-ES'))
    await act(() => router.navigate('/'))
    await user.click(await screen.findByRole('button', { name: 'Seguir editando' }))
    expect(router.state.location.pathname).toBe('/wizard')
    await user.click(within(dialog()).getByRole('button', { name: 'Cancelar' }))
    await user.click(await screen.findByRole('button', { name: 'Descartar cambios' }))
    await waitFor(() => expect(open).toHaveFocus())
    await user.click(open)
    expect(within(dialog()).getByLabelText('Origen ficticio')).toHaveValue('')
    await user.keyboard('{Escape}')
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
  }, 15_000)
})
