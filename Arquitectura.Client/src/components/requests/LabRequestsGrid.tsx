import { Button } from '@/components/ui/button'
import { useGeneratePdfJob } from '@/components/jobs/useGeneratePdfJob'
import { DataGrid } from '@/components/data-grid'
import { createRendererRegistry, EnumRenderer } from '@/components/data-grid/renderers'
import { useOrganizationScope } from '@/components/organizations/organizationScope'
import { parsePositiveBigintText } from '@/services/organizationsApi'
import { t, useUiLocale } from '@/lib/uiText'

// Only the lab request State is a declared enum. Arbitrary row text remains literal.
const renderers = createRendererRegistry().registerColumn('State', EnumRenderer)

interface Props { onRowActivate?: (requestId: string) => void }

/** Actual organization-scoped DataTable; global Weather remains outside this lease. */
export function LabRequestsGrid({ onRowActivate }: Props) {
  useUiLocale()
  const scope = useOrganizationScope()
  const pdf = useGeneratePdfJob()
  if (!scope.permissions.includes('requests.read') && !scope.permissions.includes('requests.read.own')) return null
  function activate(value:unknown){
    const id=parsePositiveBigintText(value)
    if(id&&scope.isCurrent())onRowActivate?.(id)
  }
  return <section aria-label={t('labRequests.title')} className="space-y-3">
    <h3 className="font-semibold">{t('labRequests.title')}</h3>
    <p className="text-sm text-muted-foreground">{t('labRequests.description')}</p>
    <DataGrid tableKey="LabRequests" rowIdKey="Id" renderers={renderers}
      bulkActions={pdf.enabled ? selection => {
        const id = selection.scope === 'rows' && selection.count === 1 ? parsePositiveBigintText(selection.rowIds[0]) : null
        return id ? <Button type="button" variant="outline" size="sm" disabled={pdf.pending} onClick={() => void pdf.generate(id)}>{t('jobs.generatePdf')}</Button> : null
      } : undefined}
      onRowActivate={onRowActivate ? row=>activate(row.Id) : undefined}
      rowActions={onRowActivate ? row=>{const id=parsePositiveBigintText(row.Id);return id?<Button type="button" variant="outline" size="sm" aria-label={t('labRequests.open',{id})} onClick={()=>activate(id)}>{t('labRequests.detail')}</Button>:null}:undefined} />
    {pdf.notice && <p role={pdf.notice.error ? 'alert' : 'status'} className="text-sm">{pdf.notice.text}</p>}
  </section>
}
