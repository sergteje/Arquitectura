import { decimalToScaled, maxScaledInteger, parseScaledInteger } from '@/shared/utils/scaledDecimal'

export const maxDocumentLines = 50
export type LineField = 'description' | 'quantity' | 'price' | 'discount'
export type DocumentLineValues = Record<LineField, string>
export type DocumentLine = DocumentLineValues & { id: string }
export type LineCheck = { invalid: LineField[]; overflow: boolean; minor: bigint | null }

function scaled(value: string, scale: number): bigint | null {
  return parseScaledInteger(decimalToScaled(value, scale))
}

/** Lab rule: EUR cents, quantity thousandths, discount hundredths of percent.
 * One half-up rounding per net line; document total sums rounded lines. */
export function checkDocumentLine(line: DocumentLineValues): LineCheck {
  const invalid: LineField[] = []
  const quantity = scaled(line.quantity, 3)
  const price = scaled(line.price, 2)
  const discount = line.discount === '' ? 0n : scaled(line.discount, 2)
  if (!line.description.trim() || line.description.length > 200) invalid.push('description')
  if (quantity === null || quantity <= 0n) invalid.push('quantity')
  if (price === null) invalid.push('price')
  if (discount === null || discount > 10000n) invalid.push('discount')
  if (invalid.length || quantity === null || price === null || discount === null) return { invalid, overflow: false, minor: null }
  const minor = (quantity * price * (10000n - discount) + 5000000n) / 10000000n
  return minor > maxScaledInteger ? { invalid, overflow: true, minor: null } : { invalid, overflow: false, minor }
}

export function checkDocument(lines: readonly DocumentLineValues[]) {
  const checks = lines.map(checkDocumentLine)
  const invalidRows = checks.filter(check => check.minor === null).length
  const sum = checks.reduce((total, check) => total + (check.minor ?? 0n), 0n)
  const overflow = sum > maxScaledInteger
  return { checks, invalidRows, overflow, minor: invalidRows || overflow || lines.length < 1 || lines.length > maxDocumentLines ? null : sum }
}

/** Appending only, no spreadsheet/formula interpretation, no truncation or partial import. */
export function parseDocumentTsv(raw: string, capacity: number): DocumentLineValues[] | null {
  if (raw.length > 25000 || capacity < 1) return null
  const rows = raw.replace(/\r\n/g, '\n').replace(/\n$/, '').split('\n')
  if (rows.length > Math.min(capacity, maxDocumentLines)) return null
  const lines: DocumentLineValues[] = []
  for (const row of rows) {
    const cols = row.split('\t')
    if (cols.length !== 3 && cols.length !== 4) return null
    const [description, quantity, price, discount = ''] = cols
    const line = { description, quantity, price, discount }
    if (description.includes('\r') || checkDocumentLine(line).minor === null) return null
    lines.push(line)
  }
  return lines
}
