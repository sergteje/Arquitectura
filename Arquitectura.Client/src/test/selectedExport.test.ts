import { describe, expect, it } from 'vitest'
import type { GridColumnDefinition, GridDefinition, GridFilterGroup, GridQueryRequest } from '@/components/data-grid/types'
import { buildSelectedExport } from '@/components/data-grid/components/export/selectedExport'
import { createRowIdGetter, resolveSelectedExportKey } from '@/components/data-grid/engine/selectionEngine'

const query: GridQueryRequest = {
  page: 5, pageSize: 10, search: 'warm',
  sorting: [{ id: 'Id', desc: true }],
  filters: [{ id: 'Id', operator: 'equals', value: 42 }],
  filterGroup: {
    operator: 'or',
    filters: [{ id: 'Summary', operator: 'contains', value: 'rain' }],
    groups: [{ operator: 'and', filters: [{ id: 'Date', operator: 'after', value: '2026-12-20' }], groups: [] }],
  },
}
const base = {
  query, rowIds: ['12', '42'], allMatching: false, identityKey: 'Id', remote: true, ready: true,
}

describe('selected-row export query', () => {
  it('intersects the exact selection with existing flat and nested filters without mutation', () => {
    const before = structuredClone(query)
    expect(buildSelectedExport(base)).toEqual({
      request: {
        ...query, page: 1, allFiltered: true,
        filters: [...query.filters, { id: 'Id', operator: 'in', value: [12, 42] }],
      },
    })
    expect(query).toEqual(before)
  })

  it('uses the ordinary all-filtered query for a selected all-matching set, not IDs', () => {
    expect(buildSelectedExport({ ...base, allMatching: true, rowIds: [], identityKey: null })).toEqual({
      request: { ...query, page: 1, allFiltered: true },
    })
  })

  it.each(['', '01', '1e2', '1.2', ' 5', 'Infinity', '__unexportable_row_0', '9007199254740993'])(
    'rejects malformed or inexact identity %s', rowId => {
      expect(buildSelectedExport({ ...base, rowIds: [rowId] })).toMatchObject({
        request: null, reason: expect.stringContaining('identificador único válido'),
      })
    },
  )

  it('fails closed for missing, repeated, unsupported or stale identities and grouped data', () => {
    for (const change of [
      { rowIds: [] }, { rowIds: ['12', '12'] }, { identityKey: null }, { remote: false }, { ready: false },
      { query: { ...query, groupBy: ['Summary'] } }, { query: { ...query, groupPath: [{ id: 'Summary', value: 'warm' }] } },
    ]) {
      expect(buildSelectedExport({ ...base, ...change }).request).toBeNull()
    }
  })

  it('accepts 100 selected IDs but never truncates 101 selected IDs', () => {
    const rowIds = Array.from({ length: 100 }, (_, index) => String(index + 1))
    expect(buildSelectedExport({ ...base, rowIds }).request?.filters.at(-1)?.value).toHaveLength(100)
    expect(buildSelectedExport({ ...base, rowIds: [...rowIds, '101'] })).toMatchObject({
      request: null, reason: expect.stringContaining('100 filas concretas'),
    })
  })

  it('counts all flat/nested rules and rejects exhausted rule, nesting and value budgets', () => {
    const filters = Array.from({ length: 19 }, () => ({ id: 'Id', operator: 'equals', value: 1 }))
    expect(buildSelectedExport({ ...base, query: { ...query, filterGroup: undefined, filters } }).request?.filters).toHaveLength(20)
    expect(buildSelectedExport({ ...base, query: { ...query, filters } })).toMatchObject({
      request: null, reason: expect.stringContaining('límite de reglas'),
    })
    let deep: GridFilterGroup = { operator: 'and', filters: [{ id: 'Id', operator: 'equals', value: 1 }], groups: [] }
    for (let i = 0; i < 4; i++) deep = { operator: 'and', filters: [], groups: [deep] }
    expect(buildSelectedExport({ ...base, query: { ...query, filterGroup: deep } }).request).toBeNull()
    expect(buildSelectedExport({ ...base, query: {
      ...query, filters: [{ id: 'Summary', operator: 'contains', value: 'x'.repeat(32_768) }],
    } })).toMatchObject({ request: null, reason: expect.stringContaining('límite de valores') })
  })
})

describe('selected export identity declaration', () => {
  const identity = {
    key: 'Id', dataType: 'integer', filterable: true, allowedOperators: ['equals', 'in'],
    metadata: { selectedExportKey: true },
  } as GridColumnDefinition
  const definition = {
    capabilities: { selection: true, export: true }, columns: [identity],
  } as GridDefinition

  it('opts in only a unique supported identity on a remote provider', () => {
    expect(resolveSelectedExportKey(definition, 'id', true)).toBe('Id')
    expect(resolveSelectedExportKey(definition, 'other', true)).toBeNull()
    expect(resolveSelectedExportKey(definition, 'Id', false)).toBeNull()
    expect(resolveSelectedExportKey({ ...definition, columns: [identity, { ...identity, key: 'Other' }] }, 'Id', true)).toBeNull()
    for (const change of [{ filterable: false }, { allowedOperators: ['equals'] }, { metadata: null }, { dataType: 'string' }]) {
      expect(resolveSelectedExportKey({ ...definition, columns: [{ ...identity, ...change }] }, 'Id', true)).toBeNull()
    }
  })

  it('does not present a missing or invalid ID as the page-relative index', () => {
    const getId = createRowIdGetter('Id', true)
    expect(getId({ Id: 41 }, 0)).toBe('41')
    expect(getId({ Id: null }, 41)).toBe('__unexportable_row_41')
    expect(getId({ Id: '42' }, 0)).toBe('__unexportable_row_0')
    expect(getId({ Id: 1.2 }, 0)).toBe('__unexportable_row_0')
    expect(getId({ Id: Number.MAX_SAFE_INTEGER + 1 }, 0)).toBe('__unexportable_row_0')
    expect(createRowIdGetter('Id')({ Id: null }, 41)).toBe('41')
  })
})
