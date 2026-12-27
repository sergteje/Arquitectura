import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { TextField, SelectField } from '@/components/ui/fields'
import { PendingButton } from '@/components/ui/pending-button'

afterEach(cleanup)

describe('reusable form controls', () => {
  it('associates labels, hints and only present errors; repeated labels get unique IDs', () => {
    const { rerender } = render(<>
      <p id="external-hint">Reference</p>
      <TextField label="Amount" required name="amount" inputMode="decimal" defaultValue="9007199254740993.1250"
        hint="Exact decimal" error="Invalid amount" aria-describedby="external-hint"/>
      <TextField label="Amount" id="fixed-amount" readOnly defaultValue="0"/>
    </>)
    const [editable, readonly] = screen.getAllByLabelText('Amount')
    expect(editable.id).not.toBe(readonly.id)
    expect(readonly).toHaveAttribute('id', 'fixed-amount')
    expect(readonly).toHaveAttribute('readonly')
    expect(editable).toBeRequired()
    expect(editable).toHaveAttribute('aria-invalid', 'true')
    expect(editable).toHaveAccessibleDescription('Reference Exact decimal Invalid amount')
    expect(screen.getByRole('alert')).toHaveTextContent('Invalid amount')
    expect(editable).toHaveValue('9007199254740993.1250')

    rerender(<>
      <p id="external-hint">Reference</p>
      <TextField label="Amount" required name="amount" inputMode="decimal" defaultValue="9007199254740993.1250"
        hint="Exact decimal" aria-describedby="external-hint"/>
      <TextField label="Amount" id="fixed-amount" readOnly defaultValue="0"/>
    </>)
    expect(editable).toHaveAttribute('aria-invalid', 'false')
    expect(editable).toHaveAccessibleDescription('Reference Exact decimal')
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(readonly).not.toHaveAttribute('aria-describedby')
  })

  it('submits native values without numeric or date coercion and honors disabled scope', () => {
    const submit = vi.fn()
    render(<form onSubmit={event => {
      event.preventDefault()
      submit(Object.fromEntries(new FormData(event.currentTarget)))
    }}>
      <SelectField label="Company" name="company" required defaultValue="9007199254740993">
        <option value="9007199254740993">Test company</option>
      </SelectField>
      <TextField label="Amount" name="amount" inputMode="decimal" defaultValue="99999999999999.9999"/>
      <TextField label="Document date" type="date" name="date" defaultValue="2028-02-29"/>
      <fieldset disabled><TextField label="Locked" name="locked" defaultValue="ignored"/></fieldset>
      <PendingButton type="submit" pending={false}>Save</PendingButton>
    </form>)
    expect(screen.getByLabelText('Company')).toHaveValue('9007199254740993')
    expect(screen.getByLabelText('Locked')).toBeDisabled()
    fireEvent.click(screen.getByRole('button', { name: 'Save' }))
    expect(submit).toHaveBeenCalledWith({ company: '9007199254740993', amount: '99999999999999.9999', date: '2028-02-29' })
  })

  it('pending and independently disabled button states are not conflated', () => {
    const click = vi.fn()
    const { rerender } = render(<PendingButton pending pendingLabel="Saving" onClick={click}>Save</PendingButton>)
    const button = screen.getByRole('button', { name: 'Saving' })
    expect(button).toBeDisabled()
    expect(button).toHaveAttribute('aria-busy', 'true')
    fireEvent.click(button)
    expect(click).not.toHaveBeenCalled()
    rerender(<PendingButton pending={false} disabled onClick={click}>Save</PendingButton>)
    expect(button).toBeDisabled()
    expect(button).toHaveAttribute('aria-busy', 'false')
    rerender(<PendingButton pending={false} onClick={click}>Save</PendingButton>)
    fireEvent.click(button)
    expect(click).toHaveBeenCalledTimes(1)
  })
})
