import { t, useUiLocale, type UiTextKey } from '@/lib/uiText'
import type { ImportIssue, ImportPreview } from '@/services/requestImportsApi'

const issueKeys: Readonly<Record<string, UiTextKey>> = {
  IMPORT_COLUMN_COUNT: 'import.issueColumnCount',
  IMPORT_TEXT_REQUIRED: 'import.issueRequired',
  IMPORT_TEXT_TYPE: 'import.issueType',
  IMPORT_TEXT_LENGTH: 'import.issueLength',
  IMPORT_WHITESPACE_NORMALIZED: 'import.issueWhitespace',
  IMPORT_FORMULA_LIKE_LITERAL: 'import.issueFormulaLiteral',
}
const fieldKeys: Readonly<Record<string, UiTextKey>> = {
  subject: 'import.subject', notes: 'import.notes', line: 'import.line', row: 'import.row',
}

function issueLabel(issue: ImportIssue) {
  const key = Object.prototype.hasOwnProperty.call(issueKeys, issue.code) ? issueKeys[issue.code] : undefined
  return key ? t(key) : t('import.unknownIssue', { code: issue.code })
}

function fieldLabel(field: string | null) {
  if (!field) return ''
  return Object.prototype.hasOwnProperty.call(fieldKeys, field) ? t(fieldKeys[field]) : field
}

export function ImportPreviewTable({ preview }: { preview: ImportPreview }) {
  useUiLocale()
  // Contain the absolutely positioned sr-only issue codes inside the scrollable region.
  return <div role="region" aria-label={t('import.reviewTitle')} tabIndex={0}
    className="relative max-h-96 min-w-0 overflow-auto rounded-lg border bg-card focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background">
    <table className="w-full min-w-[48rem] text-left text-sm">
      <caption className="sr-only">{t('import.reviewTitle')}</caption>
      <thead className="sticky top-0 z-10 bg-muted text-foreground">
        <tr>{(['import.row', 'import.worksheet', 'import.subject', 'import.notes', 'import.line', 'import.issues'] as const).map(key =>
          <th key={key} scope="col" className="border-b px-3 py-3 font-semibold">{t(key)}</th>)}</tr>
      </thead>
      <tbody>{preview.rows.map(row => <tr key={row.rowNumber} className="align-top border-b last:border-0 hover:bg-muted/30">
        <th scope="row" className="px-3 py-2 tabular-nums">{row.rowNumber}</th>
        {/* All source content is rendered as React text, never evaluated or translated. */}
        <td className="px-3 py-2 break-all">{row.worksheet ?? '—'}</td>
        <td className="px-3 py-2 whitespace-pre-wrap break-words max-w-48">{row.subject ?? '—'}</td>
        <td className="px-3 py-2 whitespace-pre-wrap break-words max-w-56">{row.notes ?? '—'}</td>
        <td className="px-3 py-2 whitespace-pre-wrap break-words max-w-48">{row.line ?? '—'}</td>
        <td className="min-w-48 px-3 py-2">{row.issues.length === 0 ? <span className="inline-block rounded bg-success-muted px-2 py-1 text-xs font-medium text-success">{t('import.noIssues')}</span> : <ul className="space-y-2">
          {row.issues.map((issue, index) => <li key={index} className="break-words">
            <span className={`inline-block rounded px-2 py-1 text-xs font-medium ${issue.severity === 'error'
              ? 'bg-destructive-muted text-destructive' : 'bg-warning-muted text-warning'}`}>{issue.severity === 'error' ? t('import.errorSeverity') : t('import.warningSeverity')}</span>
            {' · '}{fieldLabel(issue.field)}{issue.field ? ': ' : ''}<span>{issueLabel(issue)}</span>
            <span className="sr-only"> ({issue.code})</span>
          </li>)}
        </ul>}</td>
      </tr>)}</tbody>
    </table>
  </div>
}
