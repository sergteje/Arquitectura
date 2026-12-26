import { act, cleanup, render, screen, fireEvent } from '@testing-library/react'
import { createMemoryRouter, RouterProvider, Link } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { useState } from 'react'
import { FormLeaveConfirmation, useFormLeaveGuard } from '@/components/common'

function setup(dirty = true, saving = false, active = true) {
  const close = vi.fn()
  function Editor() {
    const [changed, setChanged] = useState(dirty)
    const guard = useFormLeaveGuard({ dirty: changed, saving }, () => active)
    return <>
      <button onClick={() => guard.requestLeave(close)}>Cerrar editor</button>
      <button onClick={() => { setChanged(false); close() }}>Guardar</button>
      <Link to="/other">Otra página</Link>
      <FormLeaveConfirmation guard={guard} isDark={false} />
    </>
  }
  const router = createMemoryRouter([
    { path: '/', element: <Editor /> },
    { path: '/other', element: <h1>Destino</h1> },
  ], { initialEntries: ['/'] })
  render(<RouterProvider router={router} />)
  return { close, router }
}

afterEach(cleanup)

describe('form leave guard', () => {
  it('keeps the editor on cancel and only discards after confirmation', () => {
    const { close } = setup()
    fireEvent.click(screen.getByText('Cerrar editor'))
    expect(screen.getByRole('alertdialog')).toBeVisible()
    fireEvent.click(screen.getByText('Seguir editando'))
    expect(close).not.toHaveBeenCalled()
    fireEvent.click(screen.getByText('Cerrar editor'))
    fireEvent.click(screen.getByText('Descartar cambios'))
    expect(close).toHaveBeenCalledTimes(1)
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
  })

  it('blocks SPA navigation until the user confirms; cancel keeps history', async () => {
    const { router } = setup()
    fireEvent.click(screen.getByText('Otra página'))
    fireEvent.click(screen.getByText('Seguir editando'))
    expect(router.state.location.pathname).toBe('/')
    fireEvent.click(screen.getByText('Otra página'))
    fireEvent.click(screen.getByText('Descartar cambios'))
    expect(await screen.findByText('Destino')).toBeVisible()
  })

  it('warns on browser unload while dirty but not after success', () => {
    const { close } = setup()
    const before = new Event('beforeunload', { cancelable: true })
    act(() => { window.dispatchEvent(before) })
    expect(before.defaultPrevented).toBe(true)
    fireEvent.click(screen.getByText('Guardar'))
    const after = new Event('beforeunload', { cancelable: true })
    act(() => { window.dispatchEvent(after) })
    expect(after.defaultPrevented).toBe(false)
    expect(close).toHaveBeenCalledTimes(1)
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
  })

  it('does not close the editor or prompt to discard an in-flight write', () => {
    const { close, router } = setup(true, true)
    fireEvent.click(screen.getByText('Cerrar editor'))
    fireEvent.click(screen.getByText('Otra página'))
    expect(close).not.toHaveBeenCalled()
    expect(router.state.location.pathname).toBe('/')
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
  })

  it('does not block a forced security exit', async () => {
    setup(true, false, false)
    fireEvent.click(screen.getByText('Otra página'))
    expect(await screen.findByText('Destino')).toBeVisible()
  })
})
