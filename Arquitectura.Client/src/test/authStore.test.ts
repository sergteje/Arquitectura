import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest'
import { getValidAccessToken, useAuthStore } from '../stores/authStore'

describe('useAuthStore', () => {
  beforeEach(() => {
    // Reset store
    useAuthStore.getState().logout()
    localStorage.clear()
    vi.mocked(localStorage.setItem).mockClear()
  })

  afterEach(() => vi.restoreAllMocks())

  it('should login and set user', () => {
    const login = useAuthStore.getState().login
    
    login({
      user: { id: 1, email: 'test@test.com', firstName: 'John', lastName: 'Doe' },
      accessToken: 'token123',
      refreshToken: 'refresh123',
      expiresAt: '2026-04-27',
    })
    
    const state = useAuthStore.getState()
    
    expect(state.isAuthenticated).toBe(true)
    expect(state.user?.email).toBe('test@test.com')
    expect(state.accessToken).toBe('token123')
    expect(localStorage.setItem).not.toHaveBeenCalled()
  })

  it('should logout and clear state', () => {
    const login = useAuthStore.getState().login
    const logout = useAuthStore.getState().logout
    
    login({
      user: { id: 1, email: 'test@test.com', firstName: 'John', lastName: 'Doe' },
      accessToken: 'token123',
      refreshToken: 'refresh123',
      expiresAt: '2026-04-27',
    })
    
    logout()
    
    const state = useAuthStore.getState()
    expect(state.isAuthenticated).toBe(false)
    expect(state.user).toBeNull()
  })

  it('should check if token is expired', () => {
    const login = useAuthStore.getState().login
    const isTokenExpired = useAuthStore.getState().isTokenExpired
    
    // Login with valid token (expires in the future)
    login({
      user: { id: 1, email: 'test@test.com', firstName: 'John', lastName: 'Doe' },
      accessToken: 'token123',
      refreshToken: 'refresh123',
      expiresAt: new Date(Date.now() + 3600000).toISOString(), // +1 hour
    })
    
    expect(isTokenExpired()).toBe(false)
  })
  it('shares one refresh request for concurrent callers', async () => {
    const user = { id: 1, email: 'test@test.com', firstName: 'John', lastName: 'Doe' }
    useAuthStore.getState().login({ user, accessToken: 'expired', refreshToken: 'old', expiresAt: '2000-01-01' })
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify({
      accessToken: 'new-access', refreshToken: 'new-refresh', expiresAt: new Date(Date.now() + 3600000).toISOString(),
    }), { status: 200 }))
    expect(await Promise.all([getValidAccessToken(), getValidAccessToken()])).toEqual(['new-access', 'new-access'])
    expect(fetchMock).toHaveBeenCalledTimes(1)
    expect(useAuthStore.getState().refreshToken).toBe('new-refresh')
    expect(localStorage.setItem).not.toHaveBeenCalled()
  })

  it('clears local credentials when refresh is rejected', async () => {
    const user = { id: 1, email: 'test@test.com', firstName: 'John', lastName: 'Doe' }
    useAuthStore.getState().login({ user, accessToken: 'expired', refreshToken: 'old', expiresAt: '2000-01-01' })
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(null, { status: 401 }))
    expect(await getValidAccessToken()).toBeNull()
    expect(useAuthStore.getState().isAuthenticated).toBe(false)
    expect(useAuthStore.getState().refreshToken).toBeNull()
  })

})