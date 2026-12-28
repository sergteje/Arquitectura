import { act, cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { useState } from 'react'
import { DecimalField, SwitchField, TextareaField, TextField } from '@/components/ui/fields'
import { RadioGroup, ToggleGroup } from '@/components/ui/choice-groups'
import { FieldControlExamples } from '@/modules/laboratory/features/component-suite/FieldControlExamples'
import { SessionQueryProvider } from '@/components/SessionQueryProvider'
import { useAuthStore } from '@/stores/authStore'
import { setUiLocale } from '@/lib/uiText'

afterEach(() => {
  cleanup()
  useAuthStore.getState().logout()
  setUiLocale('es-ES')
  vi.restoreAllMocks()
})

describe('fields with adornments and native choice controls', () => {
  it('keeps exact decimal drafts, label/hint/error, group actions, and native form values', async () => {
    const submit = vi.fn()
    const lookup = vi.fn()
    function Fixture() {
      const [amount, setAmount] = useState('9007199254740993,1250')
      return <form onSubmit={event => {
        event.preventDefault()
        submit(Object.fromEntries(new FormData(event.currentTarget)))
      }}>
        <DecimalField label="Amount (€)" name="amount" required hint="Exact decimal" error="Invalid amount"
          inputGroup={{ prefix: '€', suffix: 'units' }} value={amount} onValueChange={setAmount}/>
        <TextField label="Reference" name="reference" value="DEMO-02" readOnly
          inputGroup={{ actions: <button type="button" onClick={lookup}>Find reference</button> }}/>
        <TextareaField label="Notes" name="notes" defaultValue="Test" hint="Up to 5" maxLength={5} required/>
        <fieldset disabled><TextareaField label="Locked notes" name="locked" defaultValue="ignored"/></fieldset>
        <button type="submit">Save</button>
      </form>
    }
    const user = userEvent.setup()
    render(<Fixture/>)
    const amount = screen.getByRole('textbox', { name: 'Amount (€)' })
    expect(amount).toBeRequired()
    expect(amount).toHaveAccessibleDescription('Exact decimal Invalid amount')
    expect(amount).toHaveAttribute('aria-invalid', 'true')
    expect(amount).toHaveAttribute('inputmode', 'decimal')
    expect(amount).toHaveValue('9007199254740993,1250')
    fireEvent.change(amount, { target: { value: '9007199254740993,12500' } })
    expect(amount).toHaveValue('9007199254740993,12500')
    expect(screen.getByText('€')).toHaveAttribute('aria-hidden', 'true')
    expect(screen.getByRole('textbox', { name: 'Reference' })).toHaveAttribute('readonly')
    await user.click(screen.getByRole('button', { name: 'Find reference' }))
    expect(lookup).toHaveBeenCalledOnce()
    expect(submit).not.toHaveBeenCalled()
    expect(screen.getByRole('textbox', { name: 'Notes' })).toHaveAccessibleDescription('Up to 5')
    expect(screen.getByRole('textbox', { name: 'Notes' })).toHaveAttribute('maxlength', '5')
    expect(screen.getByRole('textbox', { name: 'Locked notes' })).toBeDisabled()
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(submit).toHaveBeenCalledWith({ amount: '9007199254740993,12500', reference: 'DEMO-02', notes: 'Test' })
  })

  it('uses native keyboard switch/radio controls and toggle buttons with independent state', async () => {
    function Fixture() {
      const [enabled, setEnabled] = useState(false)
      const [radio, setRadio] = useState('a')
      const [toggles, setToggles] = useState<string[]>(['a'])
      const options = [{ value: 'a', label: 'First' }, { value: 'b', label: 'Second' }, { value: 'c', label: 'Locked', disabled: true }]
      return <>
        <SwitchField label="Enabled" checked={enabled} onCheckedChange={setEnabled}/>
        <SwitchField label="Disabled switch" checked={false} onCheckedChange={setEnabled} disabled/>
        <RadioGroup label="Category" value={radio} onValueChange={setRadio} options={options}/>
        <ToggleGroup label="Details" values={toggles} onValuesChange={setToggles} options={options}/>
      </>
    }
    const user = userEvent.setup()
    render(<Fixture/>)
    const toggle = screen.getByRole('switch', { name: 'Enabled' })
    await user.tab()
    expect(toggle).toHaveFocus()
    await user.keyboard(' ')
    expect(toggle).toBeChecked()
    expect(screen.getByRole('switch', { name: 'Disabled switch' })).toBeDisabled()
    await user.tab()
    const radios = within(screen.getByRole('group', { name: 'Category' }))
    expect(radios.getByRole('radio', { name: 'First' })).toHaveFocus()
    await user.keyboard('{ArrowRight}')
    expect(radios.getByRole('radio', { name: 'Second' })).toHaveFocus()
    expect(radios.getByRole('radio', { name: 'Second' })).toBeChecked()
    expect(radios.getByRole('radio', { name: 'Locked' })).toBeDisabled()
    await user.tab()
    const choices = within(screen.getByRole('group', { name: 'Details' }))
    const first = choices.getByRole('button', { name: 'First' })
    expect(first).toHaveFocus()
    expect(first).toHaveAttribute('aria-pressed', 'true')
    await user.keyboard(' ')
    expect(first).toHaveAttribute('aria-pressed', 'false')
    await user.tab()
    const second = choices.getByRole('button', { name: 'Second' })
    expect(second).toHaveFocus()
    await user.keyboard(' ')
    expect(second).toHaveAttribute('aria-pressed', 'true')
    expect(choices.getByRole('button', { name: 'Locked' })).toBeDisabled()
  })

  it('runs real local lookup, clipboard and localized RHF/Zod validation without API writes', async () => {
    setUiLocale('es-ES')
    useAuthStore.getState().login({
      user: { id: 1, email: 'fixture@example.invalid', firstName: 'Fixture', lastName: 'User' },
      accessToken: 'access-fixture', refreshToken: 'refresh-fixture', expiresAt: new Date(Date.now() + 3600000).toISOString(),
    })
    const user = userEvent.setup()
    const clipboard = vi.spyOn(navigator.clipboard, 'writeText').mockResolvedValue(undefined)
    const network = vi.spyOn(globalThis, 'fetch')
    render(<SessionQueryProvider><FieldControlExamples/></SessionQueryProvider>)
    const lookup = screen.getByRole('button', { name: 'Buscar referencia' })
    await user.click(lookup)
    await screen.findByRole('button', { name: 'DEMO-02' })
    await user.click(screen.getByRole('searchbox'))
    await user.keyboard('{ArrowDown}{ArrowDown}{Enter}')
    expect(screen.getByRole('textbox', { name: 'Referencia seleccionada' })).toHaveValue('DEMO-02')
    expect(lookup).toHaveFocus()
    await user.click(screen.getByRole('button', { name: 'Copiar referencia' }))
    expect(clipboard).toHaveBeenCalledWith('DEMO-02')
    expect(await screen.findByText('Referencia copiada.')).toBeVisible()
    clipboard.mockRejectedValueOnce(new Error('clipboard denied by browser'))
    await user.click(screen.getByRole('button', { name: 'Copiar referencia' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('No se pudo copiar la referencia.')
    await user.click(screen.getByRole('button', { name: 'Validar ejemplo' }))
    const note = screen.getByRole('textbox', { name: 'Nota del ejemplo' })
    expect(await screen.findByText('Escribe una nota.')).toBeVisible()
    expect(note).toHaveAttribute('aria-invalid', 'true')
    expect(note).toHaveAccessibleDescription('0 de 120 caracteres. Escribe una nota.')
    act(() => setUiLocale('en-US'))
    expect(screen.getByRole('textbox', { name: 'Example note' })).toBe(note)
    expect(note).toHaveAccessibleDescription('0 of 120 characters. Enter a note.')
    await user.type(note, 'Example')
    expect(await screen.findByText('7 of 120 characters.')).toBeVisible()
    await user.click(screen.getByRole('button', { name: 'Validate example' }))
    expect(await screen.findByText('Example validated')).toBeVisible()
    expect(note).toHaveValue('Example')
    expect(network).not.toHaveBeenCalled()
  })
})
