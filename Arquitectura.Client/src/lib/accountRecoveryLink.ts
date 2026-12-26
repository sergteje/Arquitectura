export type RecoveryMode = { kind: 'forgot' } | { kind: 'reset' | 'verify'; token: string }

export function readRecoveryLink(): RecoveryMode | null {
  const values = new URLSearchParams(window.location.hash.slice(1))
  const reset = values.get('reset')
  const verify = values.get('verify')
  if (reset) return { kind: 'reset', token: reset }
  if (verify) return { kind: 'verify', token: verify }
  return null
}

