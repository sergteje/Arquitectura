import { record } from './decoders'

export interface ProblemDetails {
  type?: string
  title?: string
  status?: number
  detail?: string
  code?: string
  traceId?: string
  instance?: string
  errors?: Record<string, string[]>
}

/** Decode only the RFC 9457 fields the client consumes; malformed extensions stay unknown. */
export function parseProblemDetails(value: unknown): ProblemDetails | null {
  const row = record(value)
  if (!row) return null
  const problem: ProblemDetails = {}
  for (const key of ['type', 'title', 'detail', 'code', 'traceId', 'instance'] as const) {
    const field = row[key]
    if (typeof field === 'string') problem[key] = field
  }
  if (typeof row.status === 'number' && Number.isInteger(row.status) && row.status >= 100 && row.status <= 599) {
    problem.status = row.status
  }
  const errors = record(row.errors)
  if (errors) {
    const entries: [string, string[]][] = []
    for (const [field, messages] of Object.entries(errors)) {
      if (!Array.isArray(messages) || !messages.every((message): message is string => typeof message === 'string')) return problem
      entries.push([field, messages])
    }
    problem.errors = Object.fromEntries(entries)
  }
  return problem
}
