import { describe, expect, it } from 'vitest'
import { initialRequestDraft, isRequestDraftDirty, loadedDraftFailure, prepareRequestDraft } from '@/components/requests/requestDraftModel'
import type { CustomFieldSchema, LabRequest } from '@/services/labRequestsApi'

const schema: CustomFieldSchema = {
  schemaVersion: '0011223344556677',
  fields: [
    { fieldId: '9007199254740993', label: 'Amount', type: 'decimal', required: false, options: [] },
    { fieldId: '9007199254740994', label: 'Flag', type: 'boolean', required: true, options: [] },
  ],
}
const record: LabRequest = {
  organizationId: '9007199254740995', requestId: '9007199254740996', subject: 'Draft', notes: null,
  state: 'draft', version: 'aabbccddeeff0011', createdAtUtc: '2027-01-01T10:00:00Z', updatedAtUtc: '2027-01-01T10:00:00Z',
  lines: [{ lineNumber: 1, text: 'Line' }],
  pricing: { currency: 'KWD', totalMinor: '9007199254741', lines: [
    { quantityMilli: '9007199254740993', unitPriceMinor: '1', lineTotalMinor: '9007199254741' },
  ] },
  customFields: { schemaVersion: schema.schemaVersion, values: [
    { fieldId: schema.fields[0].fieldId, value: '123.4567' }, { fieldId: schema.fields[1].fieldId, value: false },
  ] },
}

describe('request draft model', () => {
  it('creates an independent editable model retaining exact quantity/pricing/flag and both CAS tokens', () => {
    const initial = initialRequestDraft(record)
    expect(initial.lines).toEqual([{ text: 'Line', quantity: '9007199254740.993', price: '0.001' }])
    expect(initial.values[schema.fields[1].fieldId]).toBe(false)
    expect(isRequestDraftDirty(initial, initialRequestDraft(record))).toBe(false)
    const edited = { ...initial, values: { ...initial.values, [schema.fields[0].fieldId]: '  ' }, notes: 'Changed' }
    expect(isRequestDraftDirty(initial, edited)).toBe(true)
    expect(prepareRequestDraft(edited, { record, schema })).toEqual({
      validSubject: true, payload: {
        subject: 'Draft', notes: 'Changed', lines: ['Line'], version: record.version,
        pricing: { currency: 'KWD', lines: [{ quantityMilli: '9007199254740993', unitPriceMinor: '1' }] },
        customFields: { schemaVersion: schema.schemaVersion, values: [
          { fieldId: schema.fields[0].fieldId, value: null }, { fieldId: schema.fields[1].fieldId, value: false },
        ] },
      },
    })
    expect(initial.notes).toBe('')
    expect(initial.values[schema.fields[0].fieldId]).toBe('123.4567')
  })

  it('rejects invalid subject, notes, line, decimal or custom data without a payload', () => {
    const initial = initialRequestDraft(record)
    const plan = { record, schema }
    expect(prepareRequestDraft({ ...initial, subject: ' ' }, plan)).toEqual({ validSubject: false, payload: null })
    expect(prepareRequestDraft({ ...initial, notes: 'x'.repeat(1001) }, plan).payload).toBeNull()
    expect(prepareRequestDraft({ ...initial, lines: [] }, plan).payload).toBeNull()
    expect(prepareRequestDraft({ ...initial, lines: [{ ...initial.lines[0], price: '0.0001' }] }, plan).payload).toBeNull()
    expect(prepareRequestDraft({ ...initial, values: { ...initial.values, [schema.fields[1].fieldId]: null } }, plan).payload).toBeNull()
    expect(prepareRequestDraft({ ...initial, values: { ...initial.values, [schema.fields[0].fieldId]: '123.45678' } }, plan).payload).toBeNull()
  })

  it('does not combine an obsolete schema or unauthorized/missing fields', () => {
    expect(loadedDraftFailure({ record, schema })).toBeNull()
    expect(loadedDraftFailure({ record, schema: { ...schema, schemaVersion: 'ffffffffffffffff' } })).toBe('customFields.schemaChanged')
    expect(loadedDraftFailure({ record: { ...record, customFields: undefined }, schema })).toBe('customFields.schemaChanged')
    expect(loadedDraftFailure({ record: { ...record, customFields: { ...record.customFields!, values: [
      ...record.customFields!.values, { fieldId: '50', value: 'Unexpected' },
    ] } }, schema })).toBe('labRequests.loadFailed')
  })

  it('does not invent versions or pricing for a new unpriced record', () => {
    const initial = initialRequestDraft(null)
    expect(prepareRequestDraft(initial, { record: null, schema: null })).toEqual({ validSubject: false, payload: null })
    expect(prepareRequestDraft({ ...initial, subject: 'New', lines: [{ text: 'Line', quantity: '1', price: '0' }] },
      { record: null, schema: null })).toEqual({ validSubject: true, payload: { subject: 'New', notes: null, lines: ['Line'] } })
  })
})
