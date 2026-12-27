import { parseProblemDetails, type ProblemDetails } from './problemDetails'

interface SessionAccess {
  getAccessToken: () => string | null | Promise<string | null>
  assertCurrent: () => void
}

export function isJsonResponse(response: Response): boolean {
  return response.headers.get('content-type')?.toLowerCase().includes('json') ?? false
}

type SessionResponse = { ok: true; value: Response }
  | { ok: false; status: number; problem: ProblemDetails | null }

/** Auth remains injected at the module boundary; the transport does not own session or scope. */
export function sessionTransport(session: SessionAccess, signal?: AbortSignal | null) {
  function assertActive() {
    session.assertCurrent()
    signal?.throwIfAborted()
  }

  async function request(url: string, init: RequestInit, policy: {
    authorization: 'required' | 'optional'
    jsonProblemOnly?: boolean
  }): Promise<SessionResponse> {
    assertActive()
    try {
      const token = await session.getAccessToken()
      assertActive()
      const headers = new Headers(init.headers)
      if (policy.authorization === 'required') {
        if (!token) return { ok: false, status: 401, problem: { code: 'AUTH_REQUIRED' } }
        headers.set('Authorization', `Bearer ${token}`)
      } else if (token && !headers.has('Authorization')) {
        headers.set('Authorization', `Bearer ${token}`)
      }

      const response = await fetch(url, { ...init, headers, signal })
      assertActive()
      if (response.ok) return { ok: true, value: response }
      const problem = policy.jsonProblemOnly && !isJsonResponse(response)
        ? null : parseProblemDetails(await response.json().catch(() => null))
      return { ok: false, status: response.status, problem }
    } finally {
      // A late provider rejection is stale too, not the current user's error.
      assertActive()
    }
  }

  return { request, assertActive }
}
