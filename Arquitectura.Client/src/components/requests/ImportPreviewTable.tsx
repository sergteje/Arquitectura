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
  return <div className="max-h-96 overflow-auto rounded-md border">
    <table className="w-full text-sm text-left">
      <caption className="sr-only">{t('import.reviewTitle')}</caption>
      <thead className="sticky top-0 bg-background">
        <tr>{(['import.row', 'import.worksheet', 'import.subject', 'import.notes', 'import.line', 'import.issues'] as const).map(key =>
          <th key={key} scope="col" className="border-b px-3 py-2">{t(key)}</th>)}</tr>
      </thead>
      <tbody>{preview.rows.map(row => <tr key={row.rowNumber} className="align-top border-b last:border-0">
        <th scope="row" className="px-3 py-2 tabular-nums">{row.rowNumber}</th>
        {/* All source content is rendered as React text, never evaluated or translated. */}
        <td className="px-3 py-2 break-all">{row.worksheet ?? '—'}</td>
        <td className="px-3 py-2 whitespace-pre-wrap break-words max-w-48">{row.subject ?? '—'}</td>
        <td className="px-3 py-2 whitespace-pre-wrap break-words max-w-56">{row.notes ?? '—'}</td>
        <td className="px-3 py-2 whitespace-pre-wrap break-words max-w-48">{row.line ?? '—'}</td>
        <td className="px-3 py-2 min-w-48">{row.issues.length === 0 ? t('import.noIssues') : <ul className="space-y-1">
          {row.issues.map((issue, index) => <li key={index} className={issue.severity === 'error' ? 'text-destructive' : 'text-foreground'}>
            <span className="font-medium">{issue.severity === 'error' ? t('import.errorSeverity') : t('import.warningSeverity')}</span>
            {' · '}{fieldLabel(issue.field)}{issue.field ? ': ' : ''}<span>{issueLabel(issue)}</span>
            <span className="sr-only"> ({issue.code})</span>
          </li>)}
        </ul>}</td>
      </tr>)}</tbody>
    </table>
  </div>
}
