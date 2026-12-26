import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { RemoteRecordLookup, type LookupRequest, type LookupPage } from '@/components/common'
import { SessionQueryProvider } from '@/components/SessionQueryProvider'
import { useAuthStore } from '@/stores/authStore'

type RecordFixture = { id: string; label: string }
function login(id: number) {
  useAuthStore.getState().login({
    user: { id, email: 'fixture@example.invalid', firstName: 'Fixture', lastName: 'User' },
    accessToken: 'access-' + id,
    refreshToken: 'refresh-' + id,
    expiresAt: new Date(Date.now() + 3600000).toISOString(),
  })
}
function page(label: string, next = false): LookupPage<RecordFixture> {
  return { items: [{ id: label, label }], hasNextPage: next }
}
function fixture(loadPage: (request: LookupRequest) => Promise<LookupPage<RecordFixture>>, scopeKey = 'A', onSelect = vi.fn()) {
  return <SessionQueryProvider>
    <RemoteRecordLookup sourceKey="fixture" scopeKey={scopeKey} loadPage={loadPage}
      getId={item => item.id} getLabel={item => item.label} onSelect={onSelect} />
  </SessionQueryProvider>
}
beforeEach(() => login(1))
afterEach(() => { cleanup(); useAuthStore.getState().logout() })

describe('remote record lookup', () => {
  it('cancels old requests and never offers out-of-order results', async () => {
    const old = Promise.withResolvers<LookupPage<RecordFixture>>()
    const next = Promise.withResolvers<LookupPage<RecordFixture>>()
    const load = vi.fn(({ search }: LookupRequest) => search === '' ? old.promise : next.promise)
    render(fixture(load))
    await waitFor(() => expect(load).toHaveBeenCalledTimes(1))
    fireEvent.change(screen.getByRole('searchbox'), { target: { value: 'new' } })
    await waitFor(() => expect(load).toHaveBeenCalledTimes(2))
    expect(load.mock.calls[0][0].signal.aborted).toBe(true)
    expect(load.mock.calls[1][0].search).toBe('new')
    await act(async () => next.resolve(page('Newest result')))
    expect(await screen.findByRole('button', { name: 'Newest result' })).toBeVisible()
    await act(async () => old.resolve(page('Late old result')))
    expect(screen.queryByText('Late old result')).not.toBeInTheDocument()
  })

  it('isolates context and session changes from cached and pending results', async () => {
    const pending = Promise.withResolvers<LookupPage<RecordFixture>>()
    const load = vi.fn< (request: LookupRequest) => Promise<LookupPage<RecordFixture>>>()
      .mockResolvedValueOnce(page('A private')).mockReturnValueOnce(pending.promise).mockResolvedValue(page('B private'))
    const view = render(fixture(load))
    expect(await screen.findByText('A private')).toBeVisible()
    view.rerender(fixture(load, 'B'))
    expect(screen.queryByText('A private')).not.toBeInTheDocument()
    await waitFor(() => expect(load).toHaveBeenCalledTimes(2))
    act(() => login(2))
    expect(await screen.findByText('B private')).toBeVisible()
    await act(async () => pending.resolve(page('Late private')))
    expect(screen.queryByText('Late private')).not.toBeInTheDocument()
    expect(load.mock.calls[1][0].signal.aborted).toBe(true)
  })

  it('uses explicit pagination and keyboard selection with stable records', async () => {
    const select = vi.fn()
    const load = vi.fn(async ({ page: number }: LookupRequest) => page('Record ' + number, number === 1))
    render(fixture(load, 'A', select))
    await screen.findByText('Record 1')
    fireEvent.click(screen.getByRole('button', { name: 'Siguiente' }))
    const result = await screen.findByRole('button', { name: 'Record 2' })
    expect(load.mock.calls[1][0].page).toBe(2)
    const user = userEvent.setup()
    await user.click(screen.getByRole('searchbox'))
    await user.keyboard('{ArrowDown}{Enter}')
    expect(result).toHaveFocus()
    expect(select).toHaveBeenCalledWith({ id: 'Record 2', label: 'Record 2' })
  })

  it('handles error, retry, and empty records without offering invalid IDs', async () => {
    const load = vi.fn< (request: LookupRequest) => Promise<LookupPage<RecordFixture>>>()
      .mockResolvedValueOnce({ items: [{ id: '', label: 'Invalid' }], hasNextPage: false })
      .mockResolvedValue({ items: [], hasNextPage: false })
    render(fixture(load))
    expect(await screen.findByRole('alert')).toHaveTextContent('No se pudieron cargar los registros.')
    expect(screen.queryByText('Invalid')).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Reintentar' }))
    expect(await screen.findByText('No se encontraron registros.')).toBeVisible()
  })
})
