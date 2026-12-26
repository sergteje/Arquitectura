import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { ChangePasswordDialog } from '@/components/auth/ChangePasswordDialog'
import { setUiLocale } from '@/lib/uiText'

afterEach(() => {
  cleanup()
  setUiLocale('es-ES')
  vi.restoreAllMocks()
})

it('relocalizes a password validation message without submission or losing entered values', () => {
  const request = vi.spyOn(globalThis, 'fetch')
  render(<ChangePasswordDialog open onOpenChange={vi.fn()} />)
  const current = crypto.randomUUID()
  const next = crypto.randomUUID()
  fireEvent.change(screen.getByLabelText('Contraseña actual', { exact: true }), { target: { value: current } })
  fireEvent.change(screen.getByLabelText('Nueva contraseña', { exact: true }), { target: { value: next } })
  fireEvent.change(screen.getByLabelText('Confirmar nueva contraseña', { exact: true }), { target: { value: crypto.randomUUID() } })
  fireEvent.click(screen.getByRole('button', { name: 'Cambiar contraseña' }))
  expect(screen.getByRole('alert')).toHaveTextContent('Las contraseñas nuevas no coinciden.')
  act(() => setUiLocale('en-US'))
  expect(screen.getByRole('alert')).toHaveTextContent('The new passwords do not match.')
  expect(screen.getByLabelText('Current password')).toHaveValue(current)
  expect(screen.getByLabelText('New password', { exact: true })).toHaveValue(next)
  expect(request).not.toHaveBeenCalled()
})
