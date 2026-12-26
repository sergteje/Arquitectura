import { parsePositiveBigintText } from '@/services/organizationsApi'

export interface SearchHit { id: string; subject: string }
export function parseSearchHits(value: unknown): SearchHit[] {
  if (!Array.isArray(value) || value.length > 10) return []
  const hits: SearchHit[] = []
  for (const row of value) {
    if (!row || typeof row !== 'object') continue
    const id = parsePositiveBigintText(row.Id)
    if (id && typeof row.Subject === 'string' && row.Subject.length <= 200 && !hits.some(hit => hit.id === id))
      hits.push({ id, subject: row.Subject })
  }
  return hits
}
