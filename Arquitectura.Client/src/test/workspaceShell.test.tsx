import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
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
beforeEach(() => vi.stubGlobal('localStorage', createMemoryStorage()))
afterEach(() => { cleanup(); vi.unstubAllGlobals() })

describe('workspace navigation', () => {
  it('uses the single router guard and unmounts inactive content rather than leaving hidden modules', async () => {
    function Layout() {
      const guard = useFormLeaveGuard({ dirty: true, saving: false })
      return <>
        <WorkspaceNavigation userId={1} scope={{ organizationId: first, permissions }}/>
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
    const a = render(<MemoryRouter><WorkspaceNavigation userId={1} scope={{ organizationId: first, permissions }}/></MemoryRouter>)
    const toggle = screen.getByRole('button', { name: 'Marcar favorito: Mis trabajos' })
    fireEvent.click(toggle)
    expect(toggle).toHaveAttribute('aria-pressed', 'true')
    expect(JSON.parse(localStorage.getItem(key)!)).toEqual(['jobs'])
    a.unmount()
    const b = render(<MemoryRouter><WorkspaceNavigation userId={1} scope={{ organizationId: second, permissions }}/></MemoryRouter>)
    expect(screen.getByRole('button', { name: 'Marcar favorito: Mis trabajos' })).toHaveAttribute('aria-pressed', 'false')
    b.unmount()
    const c = render(<MemoryRouter><WorkspaceNavigation userId={2} scope={{ organizationId: first, permissions }}/></MemoryRouter>)
    expect(screen.getByRole('button', { name: 'Marcar favorito: Mis trabajos' })).toHaveAttribute('aria-pressed', 'false')
    c.unmount()
    render(<MemoryRouter><WorkspaceNavigation userId={1} scope={{ organizationId: first, permissions: ['requests.read'] }}/></MemoryRouter>)
    expect(within(screen.getByRole('navigation', { name: 'Menú de módulos' })).queryByText('Mis trabajos')).not.toBeInTheDocument()
  })

  it('only returns canonical bounded identities and subject from authorized server rows', () => {
    expect(parseSearchHits([{ Id: '9007199254740993', Subject: 'Exact', Notes: 'not shown' }, { Id: 9007199254740992, Subject: 'Wrong' }, { Id: '9007199254740993', Subject: 'Duplicate' }])).toEqual([{ id: '9007199254740993', subject: 'Exact' }])
    expect(parseSearchHits(Array.from({ length: 11 }, () => ({ Id: '1', Subject: 'overflow' })))).toEqual([])
  })
})
