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

  // Check in finally so a provider rejecting after a session change cannot expose stale errors.
  async function read<T>(operation: () => T | Promise<T>): Promise<T> {
    assertActive()
    try {
      return await operation()
    } finally {
      assertActive()
    }
  }

  async function request(url: string, init: RequestInit, policy: {
    authorization: 'required' | 'optional'
    jsonProblemOnly?: boolean
  }): Promise<SessionResponse> {
    const token = await read(session.getAccessToken)
    const headers = new Headers(init.headers)
    if (policy.authorization === 'required') {
      if (!token) return { ok: false, status: 401, problem: { code: 'AUTH_REQUIRED' } }
      headers.set('Authorization', `Bearer ${token}`)
    } else if (token && !headers.has('Authorization')) {
      headers.set('Authorization', `Bearer ${token}`)
    }

    const response = await read(() => fetch(url, { ...init, headers, signal }))
    if (response.ok) return { ok: true, value: response }
    const problem = await read(async () => policy.jsonProblemOnly && !isJsonResponse(response)
      ? null : parseProblemDetails(await response.json().catch(() => null)))
    return { ok: false, status: response.status, problem }
  }

  return { request, read }
}
