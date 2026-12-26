import type { GridExportRequest, GridFilterEntry, GridFilterGroup, GridQueryRequest } from '../../types/grid'
import { maxFilterArrayLength, maxFilterDepth, maxFilterGroups, maxFilterRules, maxFilterValueBudget } from '../filters/filterValues'

interface SelectionContext {
  query: GridQueryRequest
  rowIds: readonly string[]
  allMatching: boolean
  identityKey: string | null
  remote: boolean
  ready: boolean
}

type SelectedExport =
  | { request: GridExportRequest; reason?: never }
  | { request: null; reason: string }

/**
 * Explicit selection intersects the same applied criteria with one additional flat IN rule;
 * no rewriting of nested AND/OR trees, existing ID filters, or server validation.
 * All-matching selection is simply the existing remote all-filtered query.
 */
export function buildSelectedExport({
  query, rowIds, allMatching, identityKey, remote, ready,
}: SelectionContext): SelectedExport {
  if (!ready) return { request: null, reason: 'Wait for the current filters to finish loading.' }
  if (query.groupBy?.length || query.groupPath?.length) {
    return { request: null, reason: 'Ungroup the rows before exporting a selection.' }
  }
  if (!remote) return { request: null, reason: 'Selected export requires a remote grid provider.' }

  const { groupBy: _groupBy, groupPath: _groupPath, ...flat } = query
  const request: GridExportRequest = { ...flat, page: 1, allFiltered: true }
  if (!allMatching) {
    if (!identityKey) {
      return { request: null, reason: 'This grid does not declare a supported selection identity.' }
    }
    if (rowIds.length === 0 || rowIds.length > maxFilterArrayLength) {
      return { request: null, reason: `Select between 1 and ${maxFilterArrayLength} explicit rows, or select all matching rows.` }
    }

    const ids = rowIds.map(Number)
    if (ids.some((id, index) => !Number.isSafeInteger(id) || String(id) !== rowIds[index])
      || new Set(ids).size !== ids.length) {
      return { request: null, reason: 'Some selected rows do not have a valid unique identity.' }
    }

    // Append even if that identity already has a filter; the server ANDs the two.
    request.filters = [...flat.filters, { id: identityKey, operator: 'in', value: ids }]
  }

  let groups = 0
  const rules: GridFilterEntry[] = [...request.filters]
  const collect = (group: GridFilterGroup, depth: number): boolean => {
    if (depth > maxFilterDepth || ++groups > maxFilterGroups) return false
    rules.push(...group.filters)
    return group.groups.every(child => collect(child, depth + 1))
  }
  if ((request.filterGroup && !collect(request.filterGroup, 1)) || rules.length > maxFilterRules) {
    return { request: null, reason: 'The current filters leave no room within the filter rule limits.' }
  }
  let valueLength = 0
  try {
    for (const rule of rules) {
      if (rule.value !== null && rule.value !== undefined) {
        const encoded = JSON.stringify(rule.value)
        if (encoded === undefined) return { request: null, reason: 'The current filters contain an invalid value.' }
        valueLength += encoded.length
      }
      if (valueLength > maxFilterValueBudget) {
        return { request: null, reason: 'The current filters exceed the export value budget.' }
      }
    }
  } catch {
    return { request: null, reason: 'The current filters contain an invalid value.' }
  }
  return { request }
}
