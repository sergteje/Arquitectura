import { validateCustomValue, type CustomFieldSchema, type CustomValue, type LabRequest, type SaveLabRequest } from '@/services/labRequestsApi'
import { currencyScale, formatScaled, toPricingInput, type DraftLine } from './linePricing'

export interface RequestDraftValues {
  subject: string
  notes: string
  lines: DraftLine[]
  currency: string
  values: Record<string, CustomValue>
}

export type LoadedRequest = { record: LabRequest | null; schema: CustomFieldSchema | null }

/** A record and its custom-field definition must describe one coherent revision. */
export function loadedDraftFailure({ record, schema }: LoadedRequest): 'customFields.schemaChanged' | 'labRequests.loadFailed' | null {
  const custom = record?.customFields
  if (record && (schema?.fields.length ?? 0) > 0 && !custom) return 'customFields.schemaChanged'
  if (custom && custom.schemaVersion !== schema?.schemaVersion) return 'customFields.schemaChanged'
  if (custom && (custom.values.some(value => !schema?.fields.some(field => field.fieldId === value.fieldId))
    || schema?.fields.some(field => !validateCustomValue(field, custom.values.find(value => value.fieldId === field.fieldId)?.value ?? null)))) {
    return 'labRequests.loadFailed'
  }
  return null
}

/** The API has already validated exact pricing and its matching line projection. */
export function initialRequestDraft(record: LabRequest | null): RequestDraftValues {
  const pricing = record?.pricing
  const scale = pricing ? currencyScale(pricing.currency)! : 0
  return {
    subject: record?.subject ?? '',
    notes: record?.notes ?? '',
    lines: record?.lines.map((line, index) => ({
      text: line.text,
      quantity: pricing ? formatScaled(pricing.lines[index].quantityMilli, 3) : '1',
      price: pricing ? formatScaled(pricing.lines[index].unitPriceMinor, scale) : '0',
    })) ?? [{ text: '', quantity: '1', price: '0' }],
    currency: pricing?.currency ?? '',
    values: Object.fromEntries(record?.customFields?.values.map(value => [value.fieldId, value.value] as const) ?? []),
  }
}

export function isRequestDraftDirty(initial: RequestDraftValues, draft: RequestDraftValues): boolean {
  return draft.subject !== initial.subject || draft.notes !== initial.notes || draft.currency !== initial.currency
    || JSON.stringify(draft.lines) !== JSON.stringify(initial.lines) || JSON.stringify(draft.values) !== JSON.stringify(initial.values)
}

/** The validated payload retains the exact row/schema versions, decimal strings and Notes visibility contract. */
export function prepareRequestDraft(draft: RequestDraftValues, { record, schema }: LoadedRequest): {
  validSubject: boolean; payload: SaveLabRequest | null
} {
  const { subject, notes, currency, lines, values } = draft
  const validSubject = subject.trim().length > 0 && subject.length <= 200
  const validLines = lines.length >= 1 && lines.length <= 50 && lines.every(line => line.text.trim().length > 0 && line.text.length <= 200)
  const pricing = currency ? toPricingInput(currency, lines) : null
  const validFields = schema?.fields.every(field => validateCustomValue(field, values[field.fieldId] ?? null)) ?? true
  if (!validSubject || notes.length > 1000 || !validLines || !validFields || (currency && pricing === null)) {
    return { validSubject, payload: null }
  }
  return {
    validSubject,
    payload: {
      subject, notes: notes || null, lines: lines.map(line => line.text),
      ...(pricing ? { pricing } : {}),
      ...(record ? { version: record.version } : {}),
      ...(schema ? { customFields: {
        schemaVersion: schema.schemaVersion,
        values: schema.fields.map(field => {
          const value = values[field.fieldId]
          return { fieldId: field.fieldId, value: typeof value === 'string' && !value.trim() ? null : value ?? null }
        }),
      } } : {}),
    },
  }
}
