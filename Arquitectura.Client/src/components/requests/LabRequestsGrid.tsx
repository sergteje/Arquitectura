import { Button } from '@/components/ui/button'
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
  if (!scope.permissions.includes('requests.read') && !scope.permissions.includes('requests.read.own')) return null
  function activate(value:unknown){
    const id=parsePositiveBigintText(value)
    if(id&&scope.isCurrent())onRowActivate?.(id)
  }
  return <section aria-label={t('labRequests.title')} className="space-y-3">
    <h3 className="font-semibold">{t('labRequests.title')}</h3>
    <p className="text-sm text-muted-foreground">{t('labRequests.description')}</p>
    <DataGrid tableKey="LabRequests" rowIdKey="Id" renderers={renderers}
      onRowActivate={onRowActivate ? row=>activate(row.Id) : undefined}
      rowActions={onRowActivate ? row=>{const id=parsePositiveBigintText(row.Id);return id?<Button type="button" variant="outline" size="sm" aria-label={t('labRequests.open',{id})} onClick={()=>activate(id)}>{t('labRequests.detail')}</Button>:null}:undefined} />
  </section>
}
