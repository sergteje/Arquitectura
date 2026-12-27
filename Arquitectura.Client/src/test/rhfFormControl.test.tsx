import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, expect, it } from 'vitest'
import { useForm } from 'react-hook-form'
import { Form, FormControl, FormDescription, FormField, FormItem, FormLabel, FormMessage } from '@/components/ui/form'
import { Input } from '@/components/ui/input'
import { setUiLocale } from '@/lib/uiText'

afterEach(() => {
  cleanup()
  setUiLocale('es-ES')
})

function Fixture({ hint }: { hint: boolean }) {
  const form = useForm({ defaultValues: { date: '' } })
  return <Form {...form}>
    <FormField control={form.control} name="date" render={({ field }) =>
      <FormItem>
        <FormLabel>Date</FormLabel>
        <FormControl hasDescription={hint}><Input {...field} /></FormControl>
        {hint && <FormDescription>Document date</FormDescription>}
        <FormMessage />
      </FormItem>
    } />
    <button onClick={() => form.setError('date', { type: 'required', message: 'i18n:weather.dateRequired' })}>Validate</button>
    <button onClick={() => form.clearErrors('date')}>Clear</button>
  </Form>
}

it('links only present RHF hint and localized validation message, without stale references', () => {
  setUiLocale('es-ES')
  const { rerender } = render(<Fixture hint={false} />)
  const date = screen.getByLabelText('Date')
  expect(date).not.toHaveAttribute('aria-describedby')
  rerender(<Fixture hint />)
  expect(date).toHaveAccessibleDescription('Document date')
  fireEvent.click(screen.getByRole('button', { name: 'Validate' }))
  expect(date).toHaveAttribute('aria-invalid', 'true')
  expect(date).toHaveAccessibleDescription('Document date La fecha es obligatoria')
  expect(screen.getByRole('alert')).toHaveTextContent('La fecha es obligatoria')
  act(() => setUiLocale('en-US'))
  expect(date).toHaveAccessibleDescription(/Document date.+date is required/i)
  fireEvent.click(screen.getByRole('button', { name: 'Clear' }))
  expect(date).toHaveAttribute('aria-invalid', 'false')
  expect(date).toHaveAccessibleDescription('Document date')
  rerender(<Fixture hint={false} />)
  expect(date).not.toHaveAttribute('aria-describedby')
})
