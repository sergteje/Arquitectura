import { parsePositiveBigintText } from '@/services/organizationsApi'
import type { SelectedExportIdentity } from '../../engine/selectionEngine'
import { t } from '@/lib/uiText'
import type { GridExportRequest, GridFilterEntry, GridFilterGroup, GridQueryRequest } from '../../types/grid'
import { maxFilterArrayLength, maxFilterDepth, maxFilterGroups, maxFilterRules, maxFilterValueBudget } from '../filters/filterValues'

interface SelectionContext {
  query: GridQueryRequest
  rowIds: readonly string[]
  allMatching: boolean
  identityKey: string | null
  identityKind?: SelectedExportIdentity | null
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
  query, rowIds, allMatching, identityKey, identityKind = 'safeInteger', remote, ready,
}: SelectionContext): SelectedExport {
  if (!ready) return { request: null, reason: t('grid.waitFilters') }
  if (query.groupBy?.length || query.groupPath?.length) {
    return { request: null, reason: t('grid.ungroupSelection') }
  }
  if (!remote) return { request: null, reason: t('grid.remoteRequired') }

  const { groupBy: _groupBy, groupPath: _groupPath, ...flat } = query
  const request: GridExportRequest = { ...flat, page: 1, allFiltered: true }
  if (!allMatching) {
    if (!identityKey) {
      return { request: null, reason: t('grid.identityUnsupported') }
    }
    if (rowIds.length === 0 || rowIds.length > maxFilterArrayLength) {
      return { request: null, reason: t('grid.selectionLimit', { max: maxFilterArrayLength }) }
    }

    const ids = identityKind === 'int64String' ? rowIds : rowIds.map(Number)
    const valid = identityKind === 'int64String' ? rowIds.every(id => parsePositiveBigintText(id) !== null)
      : identityKind === 'safeInteger' && ids.every((id, index) => typeof id === 'number' && Number.isSafeInteger(id) && String(id) === rowIds[index])
    if (!valid || new Set<string | number>(ids).size !== ids.length) {
      return { request: null, reason: t('grid.invalidSelection') }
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
    return { request: null, reason: t('grid.ruleLimit') }
  }
  let valueLength = 0
  try {
    for (const rule of rules) {
      if (rule.value !== null && rule.value !== undefined) {
        const encoded = JSON.stringify(rule.value)
        if (encoded === undefined) return { request: null, reason: t('grid.invalidFilterValue') }
        valueLength += encoded.length
      }
      if (valueLength > maxFilterValueBudget) {
        return { request: null, reason: t('grid.valueBudget') }
      }
    }
  } catch {
    return { request: null, reason: t('grid.invalidFilterValue') }
  }
  return { request }
}
