import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { useQueryClient } from '@tanstack/react-query'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { SessionQueryProvider } from '@/components/SessionQueryProvider'
import { useGridViews } from '@/components/data-grid/hooks'
import { getValidAccessToken, useAuthStore } from '@/stores/authStore'

function login(id: number, expired = false) {
  useAuthStore.getState().login({
    user: { id, email: 'fixture@example.invalid', firstName: 'Fixture', lastName: 'User' },
    accessToken: 'access-' + id,
    refreshToken: 'refresh-' + id,
    expiresAt: expired ? '2000-01-01' : new Date(Date.now() + 3600000).toISOString(),
  })
}

function Views() {
  const loggedIn = useAuthStore((state) => state.isAuthenticated)
  const { data } = useGridViews('WeatherForecasts', { enabled: loggedIn, retry: false })
  return <div>{data?.map((view) => <span key={view.id}>{view.name}</span>)}</div>
}

function json(data: unknown) {
  return new Response(JSON.stringify(data), { headers: { 'Content-Type': 'application/json' } })
}

describe('session query isolation', () => {
  afterEach(() => {
    cleanup()
    vi.restoreAllMocks()
    useAuthStore.getState().logout()
  })

  it('never displays cached private views or late results across login, even without navigation', async () => {
    login(1)
    const old = Promise.withResolvers<Response>()
    const next = Promise.withResolvers<Response>()
    let refreshStarted = false
    const fetch = vi.spyOn(globalThis, 'fetch').mockImplementation((url, init) => {
      if (String(url).endsWith('/api/auth/refresh')) return Promise.resolve(new Response(null, { status: 401 }))
      const token = new Headers(init?.headers).get('Authorization')
      if (token === 'Bearer access-1') {
        if (refreshStarted) return old.promise
        return Promise.resolve(json([{ id: 1, name: 'Private A' }]))
      }
      expect(token).toBe('Bearer access-2')
      return next.promise
    })
    function Fixture() {
      const client = useQueryClient()
      return <><button onClick={() => void client.invalidateQueries()}>Refresh</button><Views /></>
    }
    render(<SessionQueryProvider><Fixture /></SessionQueryProvider>)
    await screen.findByText('Private A')
    refreshStarted = true
    fireEvent.click(screen.getByRole('button', { name: 'Refresh' }))
    await waitFor(() => expect(fetch).toHaveBeenCalledTimes(2))
    // The automatic refresh failure logs A out. Login B in the same SPA.
    await act(async () => {
      useAuthStore.setState({ expiresAt: '2000-01-01' })
      await getValidAccessToken()
    })
    expect(useAuthStore.getState().isAuthenticated).toBe(false)
    act(() => login(2))
    expect(screen.queryByText('Private A')).not.toBeInTheDocument()
    await act(async () => old.resolve(json([{ id: 2, name: 'Late A' }])))
    expect(screen.queryByText('Late A')).not.toBeInTheDocument()
    await act(async () => next.resolve(json([{ id: 3, name: 'Private B' }])))
    await screen.findByText('Private B')
    expect(screen.queryByText('Private A')).not.toBeInTheDocument()
  })
})
