import { act, cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryRouter, MemoryRouter, Outlet, RouterProvider } from 'react-router-dom'
import { WorkspaceCommandPalette } from '@/app/shell/WorkspaceCommandPalette'
import { ProductivityExamples } from '@/modules/laboratory/features/component-suite/ProductivityExamples'
import { useFormLeaveGuard } from '@/components/common'
import { parseOrganizationId } from '@/services/organizationsApi'
import { setUiLocale } from '@/lib/uiText'

const org = parseOrganizationId('9007199254740993')!
beforeEach(() => setUiLocale('es-ES'))
afterEach(() => { cleanup(); setUiLocale('es-ES'); vi.restoreAllMocks() })

describe('productivity controls', () => {
  it('searches local bilingual entries, supports keyboard and restores focus without a request', async () => {
    const user = userEvent.setup()
    const fetch = vi.spyOn(globalThis, 'fetch')
    render(<ProductivityExamples/>)
    const trigger = screen.getByRole('button', { name: 'Abrir paleta de ejemplo' })
    await user.click(trigger)
    const dialog = screen.getByRole('dialog', { name: 'Paleta de ejemplo' })
    const search = within(dialog).getByRole('textbox', { name: 'Buscar comando' })
    expect(search).toHaveFocus()
    await user.type(search, 'preview')
    expect(within(dialog).getByRole('button', { name: 'Vista previa' })).toBeVisible()
    expect(within(dialog).queryByRole('button', { name: 'Historial de ejemplo' })).not.toBeInTheDocument()
    await user.keyboard('{ArrowDown}')
    expect(within(dialog).getByRole('button', { name: 'Vista previa' })).toHaveFocus()
    await user.keyboard('{Enter}')
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(trigger).toHaveFocus()
    expect(screen.getByRole('status')).toHaveTextContent('Comando elegido: Vista previa')
    await user.click(trigger)
    await user.type(screen.getByRole('textbox', { name: 'Buscar comando' }), 'not-present')
    expect(screen.getByText('No hay comandos coincidentes.')).toBeVisible()
    await user.keyboard('{Enter}')
    expect(screen.getByRole('dialog')).toBeVisible()
    await user.keyboard('{Escape}')
    expect(trigger).toHaveFocus()
    act(() => setUiLocale('en-US'))
    expect(screen.getByRole('status')).toHaveTextContent('Selected command: Preview')
    expect(fetch).not.toHaveBeenCalled()
  })

  it('exposes tooltip text to assistive technology and supports focus, Escape and touch-style clicks', async () => {
    const user = userEvent.setup()
    render(<ProductivityExamples/>)
    const help = screen.getByRole('button', { name: 'Ayuda contextual' })
    expect(help).toHaveAccessibleDescription('Ayuda adicional; no es necesaria para completar una acción.')
    act(() => help.focus())
    expect(screen.getByRole('tooltip')).not.toHaveClass('sr-only')
    await user.keyboard('{Escape}')
    expect(screen.getByRole('tooltip')).toHaveClass('sr-only')
    await user.click(help)
    expect(screen.getByRole('tooltip')).not.toHaveClass('sr-only')
    await user.click(help)
    expect(screen.getByRole('tooltip')).toHaveClass('sr-only')
  })

  it('uses the verified permission-filtered route registry and single dirty navigation guard', async () => {
    const user = userEvent.setup()
    function Layout() {
      const guard = useFormLeaveGuard({ dirty: true, saving: false })
      return <><button type="button">Draft</button>
        <WorkspaceCommandPalette scope={{ organizationId: org, permissions: ['jobs.read'] }}/>
        <Outlet/>
        {guard.confirmationOpen && <button onClick={guard.confirmLeave}>Confirm navigation</button>}
      </>
    }
    const router = createMemoryRouter([{ path: '/', element: <Layout/>, children: [
      { index: true, element: <div>Draft content</div> },
      { path: 'organizations/:organizationId/jobs', element: <div>Jobs content</div> },
    ] }])
    render(<RouterProvider router={router}/>)
    const draft = screen.getByRole('button', { name: 'Draft' })
    act(() => draft.focus())
    fireEvent.keyDown(window, { key: 'k', ctrlKey: true })
    const dialog = screen.getByRole('dialog', { name: 'Paleta de comandos' })
    expect(within(dialog).queryByRole('button', { name: 'Solicitudes', exact: true })).not.toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'Mis trabajos' })).toBeVisible()
    await user.keyboard('{Escape}')
    expect(draft).toHaveFocus()
    fireEvent.keyDown(window, { key: 'k', metaKey: true })
    await user.type(screen.getByRole('textbox', { name: 'Buscar comando' }), 'jobs')
    await user.keyboard('{Enter}')
    expect(await screen.findByRole('button', { name: 'Confirm navigation' })).toBeVisible()
    expect(screen.getByText('Draft content')).toBeVisible()
    expect(screen.queryByText('Jobs content')).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Confirm navigation' }))
    expect(await screen.findByText('Jobs content')).toBeVisible()
    expect(router.state.location.pathname).toBe('/organizations/' + org + '/jobs')
  })

  it('reserves the primary shortcut for mounted request search and labels the collision-free alternative', async () => {
    const user = userEvent.setup()
    const fixture = (requestSearchAvailable: boolean) => <MemoryRouter>
      <WorkspaceCommandPalette scope={{ organizationId: org, permissions: ['requests.read'] }}
        requestSearchAvailable={requestSearchAvailable}/>
    </MemoryRouter>
    const view = render(fixture(true))
    const button = screen.getByRole('button', { name: 'Buscar módulos' })
    expect(button).toHaveAttribute('aria-keyshortcuts', 'Control+Shift+K Meta+Shift+K')
    fireEvent.keyDown(window, { key: 'k', ctrlKey: true })
    fireEvent.keyDown(window, { key: 'k', metaKey: true })
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    fireEvent.keyDown(window, { key: 'K', ctrlKey: true, shiftKey: true })
    expect(screen.getByRole('dialog', { name: 'Paleta de comandos' })).toBeVisible()
    await user.keyboard('{Escape}')
    fireEvent.keyDown(window, { key: 'K', metaKey: true, shiftKey: true })
    expect(screen.getByRole('dialog', { name: 'Paleta de comandos' })).toBeVisible()
    await user.keyboard('{Escape}')
    view.rerender(fixture(false))
    expect(button).toHaveAttribute('aria-keyshortcuts', 'Control+K Meta+K')
    fireEvent.keyDown(window, { key: 'K', ctrlKey: true, shiftKey: true })
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    fireEvent.keyDown(window, { key: 'k', ctrlKey: true })
    expect(screen.getByRole('dialog', { name: 'Paleta de comandos' })).toBeVisible()
  })

  it('never includes unverified routes, removes permissions on rerender and ignores shortcuts behind modals', () => {
    const component = (scope?: { organizationId: typeof org; permissions: string[] }) =>
      <MemoryRouter><WorkspaceCommandPalette scope={scope}/></MemoryRouter>
    const view = render(component({ organizationId: org, permissions: ['jobs.read'] }))
    fireEvent.click(screen.getByRole('button', { name: 'Buscar módulos' }))
    const dialog = screen.getByRole('dialog')
    expect(within(dialog).getByRole('button', { name: 'Mis trabajos' })).toBeVisible()
    view.rerender(component({ organizationId: org, permissions: [] }))
    expect(within(dialog).queryByRole('button', { name: 'Mis trabajos' })).not.toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'Resumen' })).toBeVisible()
    view.rerender(component())
    expect(within(dialog).queryByRole('button', { name: 'Resumen' })).not.toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'Suite de componentes' })).toBeVisible()
    fireEvent.keyDown(window, { key: 'k', ctrlKey: true })
    expect(screen.getAllByRole('dialog')).toHaveLength(1)
  })
})
