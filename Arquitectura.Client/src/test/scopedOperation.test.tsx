import { act, cleanup, renderHook } from '@testing-library/react'
import { QueryClient } from '@tanstack/react-query'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { organizationQueryFilters, organizationQueryKey, useScopedOperation, type OrganizationScope } from '@/components/organizations/organizationScope'
import { parseOrganizationId } from '@/services/organizationsApi'

function fixture() {
  const controller = new AbortController()
  const scope: OrganizationScope = {
    organizationId: parseOrganizationId('9007199254740993')!,
    userId: 7, sessionEpoch: 1, revision: 1, permissions: ['requests.read'], signal: controller.signal,
    isCurrent: () => !controller.signal.aborted,
    assertCurrent: () => controller.signal.throwIfAborted(),
    invalidateAccess: vi.fn(() => controller.abort()),
  }
  return { scope, controller }
}

afterEach(cleanup)

describe('exact scoped cache invalidation', () => {
  it('matches locale and page variants only within the full lease and resource prefix', async () => {
    const { scope } = fixture()
    const client = new QueryClient()
    const key = ['grids', 'LabRequests', 'data'] as const
    const keys = [
      organizationQueryKey(scope, [...key, { page: 1 }], 'es-ES'),
      organizationQueryKey(scope, [...key, { page: 2 }], 'en-US'),
      organizationQueryKey({ ...scope, organizationId: parseOrganizationId('9007199254740994')! }, key),
      organizationQueryKey({ ...scope, userId: 8 }, key),
      organizationQueryKey({ ...scope, sessionEpoch: 2 }, key),
      organizationQueryKey({ ...scope, revision: 2 }, key),
      organizationQueryKey({ ...scope, permissions: ['requests.read', 'requests.write'] }, key),
      organizationQueryKey({ ...scope, permissions: [] }, key),
      organizationQueryKey(scope, ['jobs']),
      organizationQueryKey(scope, ['grids', 'LabRequests', 'views']),
      organizationQueryKey(scope, ['grids', 'Other']),
      ['grids', 'WeatherForecasts', 'data'],
    ]
    try {
      for (const candidate of keys) client.setQueryData(candidate, 'fixture')
      await client.invalidateQueries(organizationQueryFilters(scope, key))
      expect(keys.map(candidate => client.getQueryState(candidate)?.isInvalidated))
        .toEqual([true, true, false, false, false, false, false, false, false, false, false, false])
    } finally { client.clear() }
  })
})

describe('scoped operation slot', () => {
  it('excludes a second click before rerender and releases only the original signal', () => {
    const { scope } = fixture()
    const { result } = renderHook(() => useScopedOperation(scope))
    let first!: AbortSignal
    act(() => {
      first = result.current.start()!
      expect(first).toBeDefined()
      expect(result.current.start()).toBeUndefined()
    })
    expect(result.current.pending).toBe(true)
    expect(result.current.current(first)).toBe(true)
    act(() => { expect(result.current.finish(first)).toBe(true) })
    expect(result.current.pending).toBe(false)
    let second!: AbortSignal
    act(() => { second = result.current.start()! })
    expect(second).not.toBe(first)
    expect(result.current.current(first)).toBe(false)
    expect(result.current.finish(first)).toBe(false)
    expect(result.current.current(second)).toBe(true)
  })

  it('aborts on scope change, unmount and lease revocation; obsolete callbacks cannot release the new slot', () => {
    const original = fixture()
    const next = fixture()
    const { result, rerender, unmount } = renderHook(
      ({ scope }) => useScopedOperation(scope), { initialProps: { scope: original.scope } },
    )
    let oldSignal!: AbortSignal
    act(() => { oldSignal = result.current.start()! })
    const obsolete = result.current
    rerender({ scope: next.scope })
    expect(oldSignal.aborted).toBe(true)
    expect(obsolete.current(oldSignal)).toBe(false)
    expect(obsolete.start()).toBeUndefined()
    expect(result.current.pending).toBe(false)
    let newSignal!: AbortSignal
    act(() => { newSignal = result.current.start()! })
    expect(obsolete.finish(oldSignal)).toBe(false)
    expect(result.current.current(newSignal)).toBe(true)
    next.controller.abort()
    expect(newSignal.aborted).toBe(true)
    expect(result.current.current(newSignal)).toBe(false)
    expect(result.current.finish(newSignal)).toBe(false)
    expect(result.current.start()).toBeUndefined()

    rerender({ scope: fixture().scope })
    let lastSignal!: AbortSignal
    act(() => { lastSignal = result.current.start()! })
    const final = result.current
    unmount()
    expect(lastSignal.aborted).toBe(true)
    expect(final.current(lastSignal)).toBe(false)
    expect(final.start()).toBeUndefined()
  })
})
