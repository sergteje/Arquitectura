import { create } from 'zustand'
import { API_BASE } from '@/lib/constants'

// Drop credentials persisted by older versions. Sessions now live only in memory.
try { localStorage.removeItem('auth-storage') } catch { /* storage unavailable */ }

interface User {
  id: number
  email: string
  firstName: string
  lastName: string
}

interface AuthState {
  // State
  user: User | null
  accessToken: string | null
  refreshToken: string | null
  expiresAt: string | null
  isAuthenticated: boolean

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

      // Login action
      login: (data) => {
        set({
          user: data.user,
          accessToken: data.accessToken,
          refreshToken: data.refreshToken,
          expiresAt: data.expiresAt,
          isAuthenticated: true,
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

let refreshing: { token: string; promise: Promise<string | null> } | null = null

export async function getValidAccessToken(): Promise<string | null> {
  const state = useAuthStore.getState()
  if (!state.isTokenExpired()) return state.accessToken
  if (!state.refreshToken || !state.user) return null
  const oldRefresh = state.refreshToken
  if (refreshing?.token === oldRefresh) return refreshing.promise
  const user = state.user
  const promise: Promise<string | null> = Promise.resolve().then(async () => {
    try {
      const response = await fetch(`${API_BASE}/api/auth/refresh`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ refreshToken: oldRefresh }),
      })
      if (!response.ok) throw new Error('Refresh rejected')
      const data = await response.json() as { accessToken: string; refreshToken: string; expiresAt: string }
      if (useAuthStore.getState().refreshToken !== oldRefresh) return null
      useAuthStore.getState().login({ ...data, user })
      return data.accessToken
    } catch {
      if (useAuthStore.getState().refreshToken === oldRefresh) useAuthStore.getState().logout()
      return null
    } finally {
      if (refreshing?.promise === promise) refreshing = null
    }
  })
  refreshing = { token: oldRefresh, promise }
  return promise
}

export async function revokeSession(): Promise<void> {
  try {
    const accessToken = await getValidAccessToken()
    if (accessToken) await fetch(`${API_BASE}/api/auth/logout`, {
      method: 'POST',
      headers: { Authorization: `Bearer ${accessToken}` },
    })
  } catch {
    // When offline the server cannot be reached; credentials must still be removed locally.
  } finally {
    useAuthStore.getState().logout()
  }
}

// Selector helpers
export const selectUser = (state: AuthState) => state.user
export const selectAccessToken = (state: AuthState) => state.accessToken
export const selectIsAuthenticated = (state: AuthState) => state.isAuthenticated
export const selectIsTokenExpired = (state: AuthState) => state.isTokenExpired()