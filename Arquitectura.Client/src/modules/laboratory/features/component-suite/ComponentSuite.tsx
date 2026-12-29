import { lazy, Suspense, useId, type ReactNode, type ComponentType } from 'react'
import { Blocks } from 'lucide-react'
import { Card, CardContent, CardDescription, CardHeader } from '@/components/ui/card'
import { t, useUiLocale, type UiTextKey } from '@/lib/uiText'
import { ActionExamples, OverlayExamples } from './ActionExamples'
import { FormExamples } from './FormExamples'
import { FieldControlExamples } from './FieldControlExamples'
import { DocumentLineExamples } from './DocumentLineExamples'
import { DataExamples } from './DataExamples'
import { FeedbackExamples } from './FeedbackExamples'
import { CompositeExamples } from './CompositeExamples'
import { AttachmentExamples } from './AttachmentExamples'
import { PlannerExamples } from './PlannerExamples'
import { ProductivityExamples } from './ProductivityExamples'
import { HierarchyExamples } from './HierarchyExamples'
import { SheetExamples } from './SheetExamples'
import { WizardExamples } from './WizardExamples'
import { MasterDetailExamples, type SuiteContextRoute } from './MasterDetailExamples'
const DateExamples = lazy(() => import('./DateExamples').then(module => ({ default: module.DateExamples })))
const SelectionExamples = lazy(() => import('./SelectionExamples').then(module => ({ default: module.SelectionExamples })))
const Charts = lazy(() => import('./ChartExamples'))

const sections = [
  { id: 'actions', title: 'suite.actions', description: 'suite.actionsDescription', Example: ActionExamples },
  { id: 'forms', title: 'suite.forms', description: 'suite.formsDescription', Example: FormExamples },
  { id: 'document-lines', title: 'suite.lines.section', description: 'suite.lines.sectionDescription', Example: DocumentLineExamples },
  { id: 'field-controls', title: 'suite.fields.section', description: 'suite.fields.description', Example: FieldControlExamples },
  { id: 'overlays', title: 'suite.overlays', description: 'suite.overlaysDescription', Example: OverlayExamples },
  { id: 'feedback', title: 'suite.feedback', description: 'suite.feedbackDescription', Example: FeedbackExamples },
  { id: 'states', title: 'suite.states', description: 'suite.statesDescription', Example: DataExamples },
  { id: 'charts', title: 'suite.charts', description: 'suite.chartsDescription', Example: Charts },
  { id: 'dates', title: 'suite.dates', description: 'suite.datesDescription', Example: DateExamples },
  { id: 'productivity', title: 'suite.productivity.title', description: 'suite.productivity.description', Example: ProductivityExamples },
  { id: 'composites', title: 'suite.composites', description: 'suite.compositesDescription', Example: CompositeExamples },
  { id: 'selectors', title: 'suite.selects', description: 'suite.selectsDescription', Example: SelectionExamples },
  { id: 'hierarchy', title: 'suite.hierarchy', description: 'suite.hierarchyDescription', Example: HierarchyExamples },
  { id: 'sheets', title: 'suite.sheets', description: 'suite.sheetsDescription', Example: SheetExamples },
  { id: 'attachments', title: 'suite.attachments', description: 'suite.attachmentsDescription', Example: AttachmentExamples },
  { id: 'wizard', title: 'suite.wizard.section', description: 'suite.wizard.description', Example: WizardExamples },
  { id: 'planner', title: 'suite.planner', description: 'suite.plannerDescription', Example: PlannerExamples },
] as const satisfies readonly { id: string; title: UiTextKey; description: UiTextKey; Example: ComponentType }[]

function ExampleSection({ id, title, description, children }: {
  id: string; title: UiTextKey; description: UiTextKey; children: ReactNode
}) {
  const heading = useId()
  return <section id={id} aria-labelledby={heading} className={'min-w-0 scroll-mt-20' + ((id === 'charts' || id === 'planner') ? ' xl:col-span-2' : '')}>
    <Card className="min-w-0 shadow-sm">
      <CardHeader className="p-4 sm:p-5">
        <h2 id={heading} className="text-lg font-semibold tracking-tight">{t(title)}</h2>
        <CardDescription>{t(description)}</CardDescription>
      </CardHeader>
      <CardContent className="min-w-0 space-y-4 p-4 pt-0 sm:p-5 sm:pt-0">{children}</CardContent>
    </Card>
  </section>
}

/** Local, disposable examples. Never compose real organization data in this catalogue. */
export function ComponentSuite({ contextRoutes }: { contextRoutes: readonly SuiteContextRoute[] }) {
  useUiLocale()
  return <div className="min-w-0 space-y-4">
    <header className="min-w-0 rounded-lg border bg-card p-4 sm:p-6">
      <p className="flex items-center gap-2 text-xs font-semibold uppercase tracking-wide text-primary"><Blocks className="size-4 shrink-0" aria-hidden="true"/>{t('suite.eyebrow')}</p>
      <h1 className="mt-2 text-2xl font-semibold tracking-tight sm:text-3xl">{t('suite.title')}</h1>
      <p className="mt-2 max-w-prose text-sm text-muted-foreground">{t('suite.description')}</p>
      <p className="mt-2 text-xs text-muted-foreground">{t('suite.catalogueNote')}</p>
    </header>
    <nav aria-label={t('suite.index')} className="flex min-w-0 flex-wrap gap-2 rounded-lg border bg-card p-3">
      {sections.map(item => <a key={item.id} href={'#' + item.id}
        className="rounded-md border px-3 py-2 text-sm font-medium hover:bg-accent focus-visible:outline-2 focus-visible:outline-ring focus-visible:outline-offset-2">{t(item.title)}</a>)}
      <a href="#master-detail" className="rounded-md border px-3 py-2 text-sm font-medium hover:bg-accent focus-visible:outline-2 focus-visible:outline-ring focus-visible:outline-offset-2">{t('suite.masterDetail')}</a>
    </nav>
    <div className="grid min-w-0 gap-4 xl:grid-cols-2">
      {sections.map(({ Example, ...item }) => <ExampleSection key={item.id} {...item}><Suspense fallback={<p role="status" className="text-sm text-muted-foreground">{t('suite.loading')}</p>}><Example/></Suspense></ExampleSection>)}
      <div className="min-w-0 xl:col-span-2"><ExampleSection id="master-detail" title="suite.masterDetail" description="suite.masterDetailDescription"><MasterDetailExamples routes={contextRoutes}/></ExampleSection></div>
    </div>
  </div>
}
