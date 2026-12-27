import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { useState, type ComponentProps } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryRouter, MemoryRouter, Outlet, RouterProvider } from 'react-router-dom'
import { WorkspaceNavigation } from '@/app/shell/WorkspaceNavigation'
import { useFormLeaveGuard } from '@/components/common'
import { parseOrganizationId } from '@/services/organizationsApi'
import { createMemoryStorage } from './persistenceTestUtils'
import { parseSearchHits } from '@/components/workspace/searchHits'

const first = parseOrganizationId('9007199254740993')!
const second = parseOrganizationId('9007199254740994')!
const permissions = ['requests.read', 'jobs.read']
function NavigationFixture(props: Pick<ComponentProps<typeof WorkspaceNavigation>, 'userId' | 'scope'>) {
  const [desktopExpanded, setDesktopExpanded] = useState(true)
  return <WorkspaceNavigation {...props} desktopExpanded={desktopExpanded} onDesktopExpandedChange={setDesktopExpanded}/>
}
beforeEach(() => vi.stubGlobal('localStorage', createMemoryStorage()))
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

describe('workspace navigation', () => {
  it('uses the single router guard and unmounts inactive content rather than leaving hidden modules', async () => {
    function Layout() {
      const guard = useFormLeaveGuard({ dirty: true, saving: false })
      return <>
        <NavigationFixture userId={1} scope={{ organizationId: first, permissions }}/>
        <Outlet/>
        {guard.confirmationOpen && <button onClick={guard.confirmLeave}>Confirm navigation</button>}
      </>
    }
    const router = createMemoryRouter([{ path: '/', element: <Layout/>, children: [
      { path: 'organizations/:organizationId/requests', element: <div>Request content</div> },
      { path: 'organizations/:organizationId/jobs', element: <div>Job content</div> },
    ] }], { initialEntries: ['/organizations/' + first + '/requests'] })
    render(<RouterProvider router={router}/>)
    expect(screen.getByText('Request content')).toBeVisible()
    expect(screen.queryByText('Job content')).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole('link', { name: 'Mis trabajos' }))
    expect(await screen.findByRole('button', { name: 'Confirm navigation' })).toBeVisible()
    expect(screen.getByText('Request content')).toBeVisible()
    expect(screen.queryByText('Job content')).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Confirm navigation' }))
    expect(await screen.findByText('Job content')).toBeVisible()
    expect(screen.queryByText('Request content')).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Mis trabajos' })).toHaveAttribute('aria-current', 'page')
    expect(screen.queryByRole('button', { name: 'Confirm navigation' })).not.toBeInTheDocument()
  })

  it('persists navigation-only favorites per user/scope and ignores unavailable sections', () => {
    const key = 'arquitectura-workspace-favorites:1:' + first
    const a = render(<MemoryRouter><NavigationFixture userId={1} scope={{ organizationId: first, permissions }}/></MemoryRouter>)
    const toggle = screen.getByRole('button', { name: 'Marcar favorito: Mis trabajos' })
    fireEvent.click(toggle)
    expect(toggle).toHaveAttribute('aria-pressed', 'true')
    expect(JSON.parse(localStorage.getItem(key)!)).toEqual(['jobs'])
    a.unmount()
    const b = render(<MemoryRouter><NavigationFixture userId={1} scope={{ organizationId: second, permissions }}/></MemoryRouter>)
    expect(screen.getByRole('button', { name: 'Marcar favorito: Mis trabajos' })).toHaveAttribute('aria-pressed', 'false')
    b.unmount()
    const c = render(<MemoryRouter><NavigationFixture userId={2} scope={{ organizationId: first, permissions }}/></MemoryRouter>)
    expect(screen.getByRole('button', { name: 'Marcar favorito: Mis trabajos' })).toHaveAttribute('aria-pressed', 'false')
    c.unmount()
    render(<MemoryRouter><NavigationFixture userId={1} scope={{ organizationId: first, permissions: ['requests.read'] }}/></MemoryRouter>)
    expect(within(screen.getByRole('navigation', { name: 'Menú de módulos' })).queryByText('Mis trabajos')).not.toBeInTheDocument()
  })

  it('collapses the desktop menu on Escape and returns keyboard focus to its toggle', () => {
    vi.stubGlobal('matchMedia', () => ({ matches: true }))
    render(<MemoryRouter><NavigationFixture userId={1} scope={{ organizationId: first, permissions }}/></MemoryRouter>)
    const nav = screen.getByRole('navigation', { name: 'Menú de módulos' })
    const expanded = screen.getByRole('button', { name: 'Contraer menú' })
    expect(expanded).toHaveAttribute('aria-expanded', 'true')
    const link = screen.getByRole('link', { name: 'Mis trabajos' })
    link.focus()
    fireEvent.keyDown(link, { key: 'Escape' })
    const collapsed = screen.getByRole('button', { name: 'Expandir menú' })
    expect(collapsed).toHaveAttribute('aria-expanded', 'false')
    expect(collapsed).toHaveFocus()
    expect(nav).toHaveClass('lg:block')
    const railLink = screen.getByRole('link', { name: 'Mis trabajos' })
    expect(railLink).toHaveAttribute('title', 'Mis trabajos')
    expect(within(railLink).getByText('Mis trabajos')).toHaveClass('lg:sr-only')
    fireEvent.click(collapsed)
    expect(screen.getByRole('button', { name: 'Contraer menú' })).toHaveAttribute('aria-expanded', 'true')
    expect(nav).toHaveClass('lg:block')
  })

  it('keeps the mobile disclosure independent from the desktop state', () => {
    vi.stubGlobal('matchMedia', () => ({ matches: false }))
    render(<MemoryRouter><NavigationFixture userId={1}/></MemoryRouter>)
    const mobile = screen.getByRole('button', { name: 'Módulos' })
    const desktop = screen.getByRole('button', { name: 'Contraer menú' })
    expect(mobile).toHaveAttribute('aria-expanded', 'false')
    fireEvent.click(mobile)
    expect(mobile).toHaveAttribute('aria-expanded', 'true')
    const link = screen.getByRole('link', { name: 'Pronósticos del tiempo' })
    link.focus()
    fireEvent.keyDown(link, { key: 'Escape' })
    expect(mobile).toHaveAttribute('aria-expanded', 'false')
    expect(mobile).toHaveFocus()
    expect(desktop).toHaveAttribute('aria-expanded', 'true')
  })

  it('only returns canonical bounded identities and subject from authorized server rows', () => {
    expect(parseSearchHits([{ Id: '9007199254740993', Subject: 'Exact', Notes: 'not shown' }, { Id: 9007199254740992, Subject: 'Wrong' }, { Id: '9007199254740993', Subject: 'Duplicate' }])).toEqual([{ id: '9007199254740993', subject: 'Exact' }])
    expect(parseSearchHits(Array.from({ length: 11 }, () => ({ Id: '1', Subject: 'overflow' })))).toEqual([])
  })
})
