import { useState } from 'react'
import { FileText, MoreHorizontal } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Checkbox } from '@/components/ui/checkbox'
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger } from '@/components/ui/dropdown-menu'
import { ButtonGroup, ContextBreadcrumb, type BreadcrumbItem } from '@/shared/ui/contextActions'
import { ResizablePanels } from '@/shared/ui/resizablePanels'
import { InlineFeedback, StatusBadge } from '@/shared/ui/operationalFeedback'
import { t, useUiLocale, type UiTextKey } from '@/lib/uiText'

const documents = [
  { id: 'DEMO-014', title: 'suite.detailDelivery', body: 'suite.detailDeliveryText', filename: 'DEMO-014.txt' },
  { id: 'DEMO-027', title: 'suite.detailReview', body: 'suite.detailReviewText', filename: 'DEMO-027.txt' },
] as const satisfies readonly { id: string; title: UiTextKey; body: UiTextKey; filename: string }[]

export interface SuiteContextRoute {
  labelKey: UiTextKey
  path: string
}

export function MasterDetailExamples({ routes }: { routes: readonly SuiteContextRoute[] }) {
  useUiLocale()
  const [selected, setSelected] = useState(0)
  const [allowed, setAllowed] = useState(false)
  const [preview, setPreview] = useState(true)
  const [approvals, setApprovals] = useState<Record<string, boolean>>({})
  const document = documents[selected]
  const approved = approvals[document.id] === true
  const setApproved = (value: boolean) => setApprovals(current => ({ ...current, [document.id]: value }))
  const breadcrumb: BreadcrumbItem[] = [...routes.map(route => ({ label: t(route.labelKey), to: route.path })), { label: document.id }]

  function select(index: number) {
    setSelected(index)
    setPreview(true)
  }

  return <>
    <ContextBreadcrumb label={t('suite.detailBreadcrumb')} items={breadcrumb}/>
    <label className="flex items-center gap-2 text-sm">
      <Checkbox checked={allowed} onCheckedChange={setAllowed}/>
      {t('suite.detailPermission')}
    </label>
    <ResizablePanels label={t('suite.detailResize')} primaryLabel={t('suite.detailMaster')}
      primary={<>
        <h3 className="text-sm font-semibold">{t('suite.detailMaster')}</h3>
        <ul className="space-y-2">
          {documents.map((item, index) => <li key={item.id}>
            <Button type="button" variant={selected === index ? 'secondary' : 'ghost'} aria-pressed={selected === index}
              className="h-auto min-h-11 w-full justify-start whitespace-normal text-left" onClick={() => select(index)}>
              <FileText className="size-4 shrink-0" aria-hidden="true"/>
              <span className="min-w-0 break-words"><span className="block text-xs text-muted-foreground">{item.id}</span>{t(item.title)}</span>
            </Button>
          </li>)}
        </ul>
      </>}
      detail={<>
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h3 className="min-w-0 break-words text-base font-semibold">{t(document.title)}</h3>
          <StatusBadge tone={approved ? 'success' : 'neutral'}>{t(approved ? 'suite.detailApproved' : 'suite.detailPending')}</StatusBadge>
        </div>
        <ButtonGroup label={t('suite.detailActions')}>
          <Button type="button" size="sm" variant="outline" aria-pressed={preview} onClick={() => setPreview(value => !value)}>{t('suite.detailPreview')}</Button>
          <Button type="button" size="sm" disabled={!allowed || approved} onClick={() => setApproved(true)}>{t('suite.detailApprove')}</Button>
          <DropdownMenu>
            <DropdownMenuTrigger asChild><Button type="button" size="sm" variant="ghost" aria-label={t('suite.detailMore')}><MoreHorizontal aria-hidden="true" className="size-4"/></Button></DropdownMenuTrigger>
            <DropdownMenuContent align="end">
              <DropdownMenuItem onSelect={() => setPreview(true)}>{t('suite.detailShow')}</DropdownMenuItem>
              <DropdownMenuItem disabled={!allowed || !approved} onSelect={() => setApproved(false)}>{t('suite.detailReopen')}</DropdownMenuItem>
            </DropdownMenuContent>
          </DropdownMenu>
        </ButtonGroup>
        <InlineFeedback tone={allowed ? 'info' : 'neutral'} role="status">{t(allowed ? 'suite.detailAllowed' : 'suite.detailDenied')}</InlineFeedback>
        {preview && <article aria-label={t('suite.detailAttachment')} className="min-w-0 space-y-2 rounded-md border bg-background p-3">
          <p className="flex min-w-0 items-center gap-2 break-all text-xs text-muted-foreground"><FileText aria-hidden="true" className="size-4 shrink-0"/>{document.filename}</p>
          <h4 className="font-semibold">{t(document.title)}</h4>
          <p className="break-words text-sm text-muted-foreground">{t(document.body)}</p>
          <p className="text-xs text-muted-foreground">{t('suite.detailSynthetic')}</p>
        </article>}
      </>}/>
  </>
}
