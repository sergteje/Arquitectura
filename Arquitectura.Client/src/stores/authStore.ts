import { create } from 'zustand'
import { API_BASE } from '@/lib/constants'

// Drop credentials persisted by older versions. Sessions now live only in memory.
try { localStorage.removeItem('auth-storage') } catch { /* storage unavailable */ }

interface User {
  id: number
  email: string
  firstName: string
  lastName: string
  emailConfirmed?: boolean
}

interface AuthState {
  // State
  user: User | null
  accessToken: string | null
  refreshToken: string | null
  expiresAt: string | null
  isAuthenticated: boolean
  sessionEpoch: number

  // Actions
  login: (data: {
    user: User
    accessToken: string
    refreshToken: string
    expiresAt: string
  }) => void

  logout: () => void

  // Helpers
  isTokenExpired: () => boolean
}

export const useAuthStore = create<AuthState>()(
    (set, get) => ({
      // Initial state
      user: null,
      accessToken: null,
      refreshToken: null,
      expiresAt: null,
      isAuthenticated: false,
      sessionEpoch: 0,

      // Login action
      login: (data) => {
        set({
          user: data.user,
          accessToken: data.accessToken,
          refreshToken: data.refreshToken,
          expiresAt: data.expiresAt,
          isAuthenticated: true,
          sessionEpoch: get().sessionEpoch + 1,
        })
      },

      // Logout action
      logout: () => {
        set({
          user: null,
          accessToken: null,
          refreshToken: null,
          expiresAt: null,
          isAuthenticated: false,
          sessionEpoch: get().sessionEpoch + 1,
        })
      },

      // Check if token is expired
      isTokenExpired: () => {
        const { expiresAt } = get()
        if (!expiresAt) return true
        
        const expiryDate = new Date(expiresAt)
        const now = new Date()
        
        // Consider expired 30 seconds before actual expiry
        const bufferMs = 30 * 1000
        return now.getTime() > expiryDate.getTime() - bufferMs
      },
    })
)

export function isCurrentSession(epoch: number): boolean {
  return useAuthStore.getState().sessionEpoch === epoch
}

export function assertCurrentSession(epoch: number): void {
  if (!isCurrentSession(epoch)) throw new DOMException('Session changed', 'AbortError')
}

let refreshing: { token: string; epoch: number; promise: Promise<string | null> } | null = null

export async function getValidAccessToken(epoch = useAuthStore.getState().sessionEpoch): Promise<string | null> {
  const state = useAuthStore.getState()
  if (!isCurrentSession(epoch)) return null
  if (!state.isTokenExpired()) return state.accessToken
  if (!state.refreshToken || !state.user) return null
  const oldRefresh = state.refreshToken
  if (refreshing?.token === oldRefresh && refreshing.epoch === epoch) return refreshing.promise
  const promise: Promise<string | null> = Promise.resolve().then(async () => {
    try {
      if (!isCurrentSession(epoch)) return null
      const response = await fetch(`${API_BASE}/api/auth/refresh`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ refreshToken: oldRefresh }),
      })
      if (!response.ok) throw new Error('Refresh rejected')
      const data = await response.json() as { accessToken: string; refreshToken: string; expiresAt: string }
      if (!isCurrentSession(epoch) || useAuthStore.getState().refreshToken !== oldRefresh) return null
      useAuthStore.setState({ accessToken: data.accessToken, refreshToken: data.refreshToken, expiresAt: data.expiresAt })
      return data.accessToken
    } catch {
      if (isCurrentSession(epoch) && useAuthStore.getState().refreshToken === oldRefresh) useAuthStore.getState().logout()
      return null
    } finally {
      if (refreshing?.promise === promise) refreshing = null
    }
  })
  refreshing = { token: oldRefresh, epoch, promise }
  return promise
}

export async function revokeSession(): Promise<void> {
  const epoch = useAuthStore.getState().sessionEpoch
  try {
    const accessToken = await getValidAccessToken(epoch)
    assertCurrentSession(epoch)
    if (accessToken) await fetch(`${API_BASE}/api/auth/logout`, {
      method: 'POST',
      headers: { Authorization: `Bearer ${accessToken}` },
    })
  } catch {
    // When offline the server cannot be reached; credentials must still be removed locally.
  } finally {
    if (isCurrentSession(epoch)) useAuthStore.getState().logout()
  }
}

// Selector helpers
export const selectUser = (state: AuthState) => state.user
export const selectAccessToken = (state: AuthState) => state.accessToken
export const selectIsAuthenticated = (state: AuthState) => state.isAuthenticated
export const selectIsTokenExpired = (state: AuthState) => state.isTokenExpired()