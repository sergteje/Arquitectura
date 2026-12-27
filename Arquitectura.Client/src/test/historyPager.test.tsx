import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import type { ReactNode } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { HistoryPager } from '@/shared/components/HistoryPager'
import { OrganizationScopeContext, type OrganizationScope } from '@/components/organizations/organizationScope'
import { LabRequestWorkflowHistory } from '@/components/requests/LabRequestWorkflowHistory'
import { OrganizationAuditPanel } from '@/components/requests/OrganizationAuditPanel'
import { organizationFailure, parseOrganizationId } from '@/services/organizationsApi'
import { getWorkflowHistory, WORKFLOW_HISTORY_MAX_PAGE, WORKFLOW_HISTORY_PAGE_SIZE } from '@/services/labRequestWorkflowApi'
import { auditMaxPage, listRequestAudit } from '@/services/labRequestAuditApi'
import { isCurrentSession, useAuthStore } from '@/stores/authStore'
import { setUiLocale } from '@/lib/uiText'

const orgId = parseOrganizationId('9007199254740993')!
const otherOrg = parseOrganizationId('9007199254740994')!
const requestId = '9007199254740995'
const otherRequest = '9007199254740996'
const occurredAtUtc = '2026-12-26T01:00:00Z'
const auditGrants = ['requests.audit.read', 'requests.read.own']
function fixture(permissions = auditGrants, organizationId = orgId) {
  const controller = new AbortController()
  const epoch = useAuthStore.getState().sessionEpoch
  const scope: OrganizationScope = {
    organizationId, userId: 7, sessionEpoch: epoch, revision: 1, permissions, signal: controller.signal,
    isCurrent: () => !controller.signal.aborted && isCurrentSession(epoch),
    assertCurrent: () => { if (!scope.isCurrent()) throw new DOMException('Scope changed', 'AbortError') },
    invalidateAccess: vi.fn(() => controller.abort()),
  }
  return { scope, controller }
}
function view(scope: OrganizationScope, children: ReactNode) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(<OrganizationScopeContext.Provider value={scope}>
    <QueryClientProvider client={client}>{children}</QueryClientProvider>
  </OrganizationScopeContext.Provider>)
}
function json(value: unknown) {
  return new Response(JSON.stringify(value), { headers: { 'Content-Type': 'application/json' } })
}
function auditPage(page: number, id = requestId, totalCount = 21) {
  return {
    items: totalCount === 0 ? [] : [{
      auditId: '9007199254740997', requestId: id, actorUserId: 42, action: 'updated',
      previousState: 'draft', state: 'draft', previousLineCount: 1, lineCount: 2, occurredAtUtc,
    }],
    page, pageSize: 20, totalCount,
  }
}
function historyPage(page: number) {
  return {
    items: page === 1
      ? [{ action: 'created', previousState: null, state: 'draft', occurredAtUtc }]
      : [{ action: 'submitted', previousState: 'draft', state: 'submitted', occurredAtUtc }],
    page, pageSize: 20, totalCount: 21,
  }
}

beforeEach(() => {
  setUiLocale('es-ES')
  useAuthStore.getState().login({ user: { id: 7, email: 'fixture@example.invalid', firstName: 'Fixture', lastName: 'User' },
    accessToken: 'access-fixture', refreshToken: 'refresh-fixture', expiresAt: new Date(Date.now() + 3600000).toISOString() })
})
afterEach(() => { cleanup(); vi.restoreAllMocks(); useAuthStore.getState().logout(); setUiLocale('es-ES') })

describe('bounded HistoryPager', () => {
  it.each([
    ['workflow', WORKFLOW_HISTORY_MAX_PAGE],
    ['audit', auditMaxPage],
  ] as const)('does not navigate beyond the %s cap, even with more records', (_consumer, maxPage) => {
    expect(maxPage).toBe(1_000_000)
    const onPageChange = vi.fn()
    render(<HistoryPager label="History fixture" page={maxPage} pageSize={20} maxPage={maxPage}
      totalCount={Number.MAX_SAFE_INTEGER} onPageChange={onPageChange}/>)
    const pager = within(screen.getByRole('navigation', { name: 'History fixture' }))
    const next = pager.getByRole('button', { name: 'Siguiente' })
    expect(next).toBeDisabled()
    fireEvent.click(next)
    expect(onPageChange).not.toHaveBeenCalled()
    fireEvent.click(pager.getByRole('button', { name: 'Anterior' }))
    expect(onPageChange).toHaveBeenCalledExactlyOnceWith(maxPage - 1)
  })

  it('disables both controls for an empty first page and formats the localized count', () => {
    const onPageChange = vi.fn()
    const { rerender } = render(<HistoryPager label="History fixture" page={1} pageSize={20} maxPage={100}
      totalCount={0} onPageChange={onPageChange}/>)
    const pager = within(screen.getByRole('navigation', { name: 'History fixture' }))
    expect(pager.getByRole('status')).toHaveTextContent('Página 1 · 0 eventos')
    expect(pager.getByRole('button', { name: 'Anterior' })).toBeDisabled()
    expect(pager.getByRole('button', { name: 'Siguiente' })).toBeDisabled()
    act(() => setUiLocale('en-US'))
    rerender(<HistoryPager label="History fixture" page={1} pageSize={20} maxPage={100}
      totalCount={12345} onPageChange={onPageChange}/>)
    expect(pager.getByRole('status')).toHaveTextContent('Page 1 · 12,345 events')
    expect(pager.getByRole('button', { name: 'Previous' })).toBeDisabled()
    fireEvent.click(pager.getByRole('button', { name: 'Next' }))
    expect(onPageChange).toHaveBeenCalledExactlyOnceWith(2)
  })
})

describe('real history and audit pager consumers', () => {
  it('rejects page 1,000,001 at both client API boundaries without an HTTP request', async () => {
    const { scope } = fixture()
    const fetch = vi.spyOn(globalThis, 'fetch')
    const signal = new AbortController().signal
    expect(await getWorkflowHistory(scope, requestId, 1_000_001, WORKFLOW_HISTORY_PAGE_SIZE, signal))
      .toEqual(organizationFailure('invalidRequest'))
    expect(await listRequestAudit(scope, { requestId: '', actorId: '', action: '' }, 1_000_001, signal))
      .toEqual(organizationFailure('invalidRequest'))
    expect(fetch).not.toHaveBeenCalled()
  })
  it('uses the exact scoped workflow route and hides old events until the requested page is confirmed', async () => {
    const deferred = Promise.withResolvers<Response>()
    const { scope } = fixture(['requests.read.own'])
    const fetch = vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(json(historyPage(1))).mockReturnValueOnce(deferred.promise)
    view(scope, <LabRequestWorkflowHistory requestId={requestId}/>)
    const region = screen.getByRole('region', { name: 'Historial de la solicitud' })
    expect(await within(region).findByText('Creación')).toBeVisible()
    expect(within(region).getByText('Borrador',{exact:true})).toHaveAttribute('data-status-tone','neutral')
    const pager = within(within(region).getByRole('navigation', { name: 'Historial de la solicitud' }))
    expect(pager.getByRole('button', { name: 'Anterior' })).toBeDisabled()
    fireEvent.click(pager.getByRole('button', { name: 'Siguiente' }))
    await waitFor(() => expect(fetch).toHaveBeenCalledTimes(2))
    expect(String(fetch.mock.calls[1][0])).toContain(`/api/organizations/${orgId}/lab-requests/${requestId}/history?page=2&pageSize=20`)
    expect(within(region).queryByText('Creación')).not.toBeInTheDocument()
    await act(async () => deferred.resolve(json(historyPage(2))))
    expect(await within(region).findByText('Envío')).toBeVisible()
    expect(within(region).getByText('Borrador → Enviada')).toHaveAttribute('data-status-tone','info')
    const last = within(within(region).getByRole('navigation', { name: 'Historial de la solicitud' }))
    expect(last.getByRole('status')).toHaveTextContent('Página 2 · 21 eventos')
    expect(last.getByRole('button', { name: 'Siguiente' })).toBeDisabled()
    expect(last.getByRole('button', { name: 'Anterior' })).toBeEnabled()
    fetch.mockResolvedValueOnce(json(historyPage(2)))
    act(() => setUiLocale('en-US'))
    expect(await screen.findByText('Submission')).toBeVisible()
    expect(screen.getByText('Draft → Submitted')).toHaveAttribute('data-status-tone','info')
    expect(screen.getByRole('button', { name: 'Next' })).toBeDisabled()
  })

  it('does not mount an audit projection without audit and request permission', () => {
    const fetch = vi.spyOn(globalThis, 'fetch')
    view(fixture(['requests.read']).scope, <OrganizationAuditPanel/>)
    expect(screen.queryByRole('region', { name: 'Centro de auditoría' })).not.toBeInTheDocument()
    expect(fetch).not.toHaveBeenCalled()
  })

  it('uses the audit pager and resets to page one on a precise new filter, with empty results disabled', async () => {
    const { scope } = fixture()
    const fetch = vi.spyOn(globalThis, 'fetch').mockImplementation(async url => {
      const query = new URL(String(url), 'http://localhost:8080').searchParams
      const filter = query.get('requestId')
      return json(auditPage(Number(query.get('page')), filter ?? requestId, filter ? 0 : 21))
    })
    view(scope, <OrganizationAuditPanel/>)
    const region = screen.getByRole('region', { name: 'Centro de auditoría' })
    expect(await within(region).findByText(requestId)).toBeVisible()
    expect(within(region).getByRole('group',{name:'Centro de auditoría'})).toHaveAttribute('tabindex','0')
    expect(within(region).getAllByText('Borrador',{exact:true}).every(state=>state.getAttribute('data-status-tone')==='neutral')).toBe(true)
    fireEvent.click(within(region).getByRole('button', { name: 'Siguiente' }))
    expect(await within(region).findByText('Página 2 · 21 eventos')).toBeVisible()
    expect(String(fetch.mock.calls[1][0])).toContain(`/api/organizations/${orgId}/lab-requests/audit?page=2&pageSize=20`)
    expect(within(region).getByRole('button', { name: 'Siguiente' })).toBeDisabled()
    fireEvent.change(within(region).getByLabelText('Filtrar por solicitud'), { target: { value: otherRequest } })
    fireEvent.click(within(region).getByRole('button', { name: 'Aplicar filtros' }))
    expect(await within(region).findByText('Sin cambios registrados')).toBeVisible()
    const reset = within(within(region).getByRole('navigation', { name: 'Centro de auditoría' }))
    expect(reset.getByRole('status')).toHaveTextContent('Página 1 · 0 eventos')
    expect(reset.getByRole('button', { name: 'Anterior' })).toBeDisabled()
    expect(reset.getByRole('button', { name: 'Siguiente' })).toBeDisabled()
    expect(String(fetch.mock.calls[2][0])).toContain(`/api/organizations/${orgId}/lab-requests/audit?page=1&pageSize=20&requestId=${otherRequest}`)
  })

  it('never paints the prior organization’s audit when a delayed old page ignores cancellation', async () => {
    const previous = fixture()
    const next = fixture(auditGrants, otherOrg)
    const deferred = Promise.withResolvers<Response>()
    const fetch = vi.spyOn(globalThis, 'fetch').mockReturnValueOnce(deferred.promise)
      .mockResolvedValueOnce(json(auditPage(1, otherRequest, 1)))
    const old = view(previous.scope, <OrganizationAuditPanel/>)
    await waitFor(() => expect(fetch).toHaveBeenCalledTimes(1))
    previous.controller.abort()
    old.unmount()
    view(next.scope, <OrganizationAuditPanel/>)
    expect(await screen.findByText(otherRequest)).toBeVisible()
    await act(async () => deferred.resolve(json(auditPage(1))))
    expect(fetch.mock.calls[0][1]?.signal?.aborted).toBe(true)
    expect(screen.queryByText(requestId)).not.toBeInTheDocument()
    expect(String(fetch.mock.calls[1][0])).toContain(`/api/organizations/${otherOrg}/lab-requests/audit`)
  })
})
