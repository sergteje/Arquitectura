import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { StrictMode } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { SessionQueryProvider } from '@/components/SessionQueryProvider'
import { WorkContextPanel } from '@/components/organizations/WorkContextPanel'
import { changeSelection, emptySelection, parseWorkContext, parseWorkContextSelection, selectionOptions, type WorkContext } from '@/components/organizations/workContext/workContextModel'
import { setUiLocale, t } from '@/lib/uiText'
import { useAuthStore } from '@/stores/authStore'
import { OrganizationNavigationHarness } from './organizationNavigationTestHarness'

const north = '9007199254740993'
const branch = '9007199254740994'
const center = '9007199254740995'
const year = '9007199254740996'
const period = '9007199254740997'
const draft = '9223372036854775807'
const version = '0011223344556677'
const base: WorkContext = {
  branches: [{ branchId: branch, name: 'Branch', canUse: true }, { branchId: '5', name: 'Restricted', canUse: false }],
  centers: [{ branchId: branch, workCenterId: center, name: 'Center' }, { branchId: '5', workCenterId: '6', name: 'Other' }],
  years: [{ fiscalYearId: year, name: '2027', startsOn: '2027-01-01', endsOn: '2027-12-31' }],
  periods: [{ fiscalYearId: year, periodId: period, name: 'January', startsOn: '2027-01-01', endsOn: '2027-01-31', isClosed: false }],
  drafts: [{ requestId: draft, subject: 'Draft', version }],
  assignments: [],
}
const selected = { branchId: branch, workCenterId: center, fiscalYearId: year, periodId: period, documentDate: '2027-01-03' }

function json(value: unknown, status = 200) { return new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } }) }
function path(url: RequestInfo | URL) { return String(url).split('/api/organizations')[1] }
function defaultResponse(suffix: string, context: unknown = base, permissions = ['organizations.roles.manage', 'requests.read', 'requests.write']) {
  if (suffix === '') return json([{ organizationId: north, name: 'North' }])
  if (suffix.endsWith('/context')) return json({ organizationId: north })
  if (suffix.endsWith('/permissions')) return json(permissions.map(code => ({ code })))
  if (suffix.endsWith('/work-context')) return json(context)
  return json({ code: 'ORGANIZATION_NOT_FOUND' }, 404)
}

beforeEach(() => {
  setUiLocale('es-ES')
  sessionStorage.clear()
  useAuthStore.getState().login({ user: { id: 1, email: 'fixture@example.invalid', firstName: 'Fixture', lastName: 'User' },
    accessToken: 'access-fixture', refreshToken: 'refresh-fixture', expiresAt: new Date(Date.now() + 3600000).toISOString() })
})
afterEach(() => { cleanup(); vi.restoreAllMocks(); useAuthStore.getState().logout(); sessionStorage.clear(); setUiLocale('es-ES') })

async function open() {
  render(<StrictMode><SessionQueryProvider><OrganizationNavigationHarness><WorkContextPanel defaultOpen /></OrganizationNavigationHarness></SessionQueryProvider></StrictMode>)
  await screen.findByRole('option', { name: 'North' })
  fireEvent.change(screen.getByLabelText(t('organization.select')), { target: { value: north } })
}
async function selectContext() {
  fireEvent.change(await screen.findByLabelText(t('work.branch')), { target: { value: branch } })
  expect(screen.queryByRole('option', { name: 'Other' })).not.toBeInTheDocument()
  fireEvent.change(screen.getByLabelText(t('work.center')), { target: { value: center } })
  fireEvent.change(screen.getByLabelText(t('work.year')), { target: { value: year } })
  fireEvent.change(screen.getByLabelText(t('work.period')), { target: { value: period } })
  fireEvent.change(screen.getByLabelText(t('work.date')), { target: { value: selected.documentDate } })
  fireEvent.change(screen.getByLabelText(t('work.draft')), { target: { value: draft } })
}

describe('work context projection and preference', () => {
  it('accepts exact BIGINT and version strings; rejects malformed responses and invalid calendar days', () => {
    expect(parseWorkContext(base)).toEqual(base)
    expect(parseWorkContext({ ...base, branches: [{ ...base.branches[0], branchId: Number(branch) }] })).toBeNull()
    expect(parseWorkContext({ ...base, branches: [{ ...base.branches[0], canUse: 'true' }] })).toBeNull()
    expect(parseWorkContext({ ...base, periods: [{ ...base.periods[0], startsOn: '2027-02-29' }] })).toBeNull()
    expect(parseWorkContext({ ...base, drafts: [{ ...base.drafts[0], version: '123' }] })).toBeNull()
    expect(parseWorkContext({ ...base, assignments: null })).toBeNull()
    expect(parseWorkContext({ ...base, centers: [[]] })).toBeNull()
  })

  it('projects only preference fields, clears dependent IDs, and requires a fresh accessible open period', () => {
    expect(parseWorkContextSelection({ ...selected, action: 'grant', targetUserId: 99 })).toEqual(selected)
    expect(parseWorkContextSelection({ ...selected, branchId: '01' })).toEqual(emptySelection)
    expect(parseWorkContextSelection({ ...selected, documentDate: '2027-02-30' })).toEqual(emptySelection)
    expect(changeSelection(selected, 'branchId', '5')).toEqual({ ...selected, branchId: '5', workCenterId: '' })
    expect(changeSelection(selected, 'fiscalYearId', '8')).toEqual({ ...selected, fiscalYearId: '8', periodId: '' })
    expect(selectionOptions(base, selected)).toMatchObject({ valid: true, branches: [base.branches[0]], centers: [base.centers[0]], periods: base.periods })
    expect(selectionOptions(base, { ...selected, branchId: '5', workCenterId: '6' })).toMatchObject({ valid: false, centers: [] })
    expect(selectionOptions(base, { ...selected, workCenterId: '6' }).valid).toBe(false)
    expect(selectionOptions(base, { ...selected, documentDate: '2027-02-01' }).valid).toBe(false)
    expect(selectionOptions({ ...base, years: [] }, selected)).toMatchObject({ valid: false, periods: [] })
    expect(selectionOptions({ ...base, periods: [{ ...base.periods[0], isClosed: true }] }, selected).valid).toBe(false)
  })
})

describe('work context scoped UI', () => {
  it('sends a single exact assignment mutation and displays the authorized server projection', async () => {
    const response = Promise.withResolvers<Response>()
    let context = base
    const fetch = vi.spyOn(globalThis, 'fetch').mockImplementation((url, init) => {
      if (path(url).endsWith('/work-context') && init?.method === 'POST') return response.promise
      return Promise.resolve(defaultResponse(path(url), context))
    })
    await open()
    await selectContext()
    expect(screen.getByText(t('work.valid'))).toBeInTheDocument()
    const assign = screen.getByRole('button', { name: t('work.assign') })
    fireEvent.click(assign)
    fireEvent.click(assign)
    await waitFor(() => expect(fetch.mock.calls.filter(([url, init]) => path(url).endsWith('/work-context') && init?.method === 'POST')).toHaveLength(1))
    const post = fetch.mock.calls.find(([url, init]) => path(url).endsWith('/work-context') && init?.method === 'POST')
    expect(JSON.parse(String(post?.[1]?.body))).toEqual({ action: 'assign', ...selected, requestId: draft, expectedVersion: version })
    expect(assign).toBeDisabled()
    context = { ...base, assignments: [{ ...selected, requestId: draft }] }
    await act(async () => response.resolve(json(context)))
    expect(await screen.findByText(/Branch \/ Center/)).toBeInTheDocument()
    await waitFor(() => expect(assign).not.toBeDisabled())
  })

  it('preserves local selections across a locale query refresh but does not show stale options while loading', async () => {
    const delayedRead = Promise.withResolvers<Response>()
    let delay = false
    vi.spyOn(globalThis, 'fetch').mockImplementation((url) => {
      if (delay && path(url).endsWith('/work-context')) return delayedRead.promise
      return Promise.resolve(defaultResponse(path(url)))
    })
    await open()
    await selectContext()
    fireEvent.click(screen.getByText(t('work.manage'), { exact: true }))
    const adminName = screen.getByLabelText(t('work.name'))
    fireEvent.change(adminName, { target: { value: 'Unsaved name' } })
    delay = true
    act(() => setUiLocale('en-US'))
    await waitFor(() => expect(screen.queryByLabelText(t('work.branch'))).not.toBeInTheDocument())
    await act(async () => delayedRead.resolve(json(base)))
    expect(await screen.findByLabelText(t('work.branch'))).toHaveValue(branch)
    expect(screen.getByLabelText(t('work.center'))).toHaveValue(center)
    expect(screen.getByLabelText(t('work.year'))).toHaveValue(year)
    expect(screen.getByLabelText(t('work.period'))).toHaveValue(period)
    expect(screen.getByLabelText(t('work.draft'))).toHaveValue(draft)
    const summary = screen.getByText(t('work.manage'), { exact: true })
    if (!summary.closest('details')?.open) fireEvent.click(summary)
    expect(screen.getByLabelText(t('work.name'))).toHaveValue('Unsaved name')
  })

  it('keeps operational child choices dependent and sends administrative UserId as bounded INT', async () => {
    const fetch = vi.spyOn(globalThis, 'fetch').mockImplementation(async (url) => defaultResponse(path(url)))
    await open()
    await selectContext()
    fireEvent.change(screen.getByLabelText(t('work.branch')), { target: { value: '' } })
    expect(screen.getByLabelText(t('work.center'))).toHaveValue('')
    expect(screen.queryByRole('option', { name: 'Center' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: t('work.assign') })).toBeDisabled()
    fireEvent.change(screen.getByLabelText(t('work.year')), { target: { value: '' } })
    expect(screen.getByLabelText(t('work.period'))).toHaveValue('')
    expect(screen.queryByRole('option', { name: 'January' })).not.toBeInTheDocument()

    fireEvent.click(screen.getByText(t('work.manage'), { exact: true }))
    fireEvent.change(screen.getByLabelText(t('work.adminBranch')), { target: { value: branch } })
    const user = screen.getByLabelText(t('work.user'))
    const grant = screen.getByRole('button', { name: t('work.grant') })
    fireEvent.change(user, { target: { value: '2147483648' } })
    expect(grant).toBeDisabled()
    fireEvent.change(user, { target: { value: '2147483647' } })
    expect(grant).not.toBeDisabled()
    fireEvent.click(grant)
    await waitFor(() => expect(fetch.mock.calls.filter(([url, init]) => path(url).endsWith('/work-context') && init?.method === 'POST')).toHaveLength(1))
    expect(await screen.findByText(t('work.saved'))).toBeInTheDocument()
    await waitFor(() => expect(grant).not.toBeDisabled())
    fireEvent.click(screen.getByRole('button', { name: t('work.revoke') }))
    await waitFor(() => expect(fetch.mock.calls.filter(([url, init]) => path(url).endsWith('/work-context') && init?.method === 'POST')).toHaveLength(2))
    expect(fetch.mock.calls.filter(([url, init]) => path(url).endsWith('/work-context') && init?.method === 'POST')
      .map(([, init]) => JSON.parse(String(init?.body)))).toEqual([
      { action: 'grant', branchId: branch, targetUserId: 2147483647 },
      { action: 'revoke', branchId: branch, targetUserId: 2147483647 },
    ])
  })

  it('refreshes a committed assignment after same-scope close/reopen before late transport settlement', async () => {
    const response = Promise.withResolvers<Response>()
    let context = base
    let reads = 0
    let holdFreshRead = false
    const freshRead = Promise.withResolvers<Response>()
    const fetch = vi.spyOn(globalThis, 'fetch').mockImplementation((url, init) => {
      if (path(url).endsWith('/work-context')) {
        if (init?.method === 'POST') return response.promise
        reads++
        if (holdFreshRead) return freshRead.promise
      }
      return Promise.resolve(defaultResponse(path(url), context))
    })
    await open()
    await selectContext()
    fireEvent.click(screen.getByRole('button', { name: t('work.assign') }))
    const posts = () => fetch.mock.calls.filter(([url, init]) => path(url).endsWith('/work-context') && init?.method === 'POST')
    await waitFor(() => expect(posts()).toHaveLength(1))
    const post = posts()[0]
    const readsBeforeClose = reads
    fireEvent.click(screen.getByRole('button', { name: t('work.title') }))
    expect(post?.[1]?.signal?.aborted).toBe(true)
    // The server can commit despite client cancellation; the old draft disappeared in its authoritative projection.
    context = { ...base, drafts: [], assignments: [{ ...selected, requestId: draft }] }
    holdFreshRead = true
    fireEvent.click(screen.getByRole('button', { name: t('work.title') }))
    await waitFor(() => expect(reads).toBeGreaterThan(readsBeforeClose))
    expect(screen.queryByLabelText(t('work.branch'))).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('work.assign') })).not.toBeInTheDocument()
    holdFreshRead = false
    await act(async () => freshRead.resolve(json(context)))
    expect(await screen.findByLabelText(t('work.branch'))).toHaveValue(branch)
    expect(await screen.findByText(/Branch \/ Center/)).toBeVisible()
    expect(screen.getByRole('button', { name: t('work.assign') })).toBeDisabled()
    expect(screen.queryByRole('option', { name: 'Draft' })).not.toBeInTheDocument()
    expect(reads).toBeGreaterThan(readsBeforeClose)
    const readsAfterReopen = reads
    await act(async () => response.resolve(json(context)))
    await waitFor(() => expect(reads).toBeGreaterThan(readsAfterReopen))
    expect(posts()).toHaveLength(1)
    expect(screen.queryByText(t('work.saved'))).not.toBeInTheDocument()
    expect(screen.queryByText(t('work.failed'))).not.toBeInTheDocument()
  })

  it('does not expose administrative writes without grants and fails closed on malformed context', async () => {
    let bad = false
    vi.spyOn(globalThis, 'fetch').mockImplementation(async url => defaultResponse(path(url),
      bad ? { ...base, periods: null } : base, ['requests.read']))
    await open()
    await screen.findByLabelText(t('work.branch'))
    expect(screen.queryByText(t('work.manage'))).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: t('work.assign') })).not.toBeInTheDocument()
    bad = true
    const refresh = screen.getAllByRole('button', { name: t('organization.refresh') }).at(-1)!
    fireEvent.click(refresh)
    expect(await screen.findByText(t('work.failed'))).toHaveAttribute('role', 'alert')
    expect(screen.queryByLabelText(t('work.branch'))).not.toBeInTheDocument()
  })
})
