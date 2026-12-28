import * as Tabs from '@radix-ui/react-tabs'
import { cn } from '@/lib/utils'
import type { ComponentProps } from 'react'

/** Sections inside a single record; RecordTabs continues to manage distinct open records. */
export const DetailTabs = Tabs.Root

export function DetailTabsList({ className, ...props }: ComponentProps<typeof Tabs.List>) {
  return <Tabs.List {...props} className={cn('flex min-w-0 w-full flex-wrap gap-1 rounded-lg border bg-muted/40 p-1', className)}/>
}

export function DetailTabsTrigger({ className, ...props }: ComponentProps<typeof Tabs.Trigger>) {
  return <Tabs.Trigger {...props} className={cn(
    'min-h-11 min-w-0 flex-1 rounded-md border border-transparent px-3 py-2 text-sm font-medium text-muted-foreground whitespace-normal break-words hover:bg-accent hover:text-accent-foreground data-[state=active]:border-border data-[state=active]:bg-card data-[state=active]:text-foreground data-[state=active]:shadow-sm disabled:opacity-50 disabled:cursor-not-allowed focus-visible:outline-2 focus-visible:outline-ring focus-visible:outline-offset-2 sm:min-h-9 sm:flex-none',
    className)}/>
}

export function DetailTabsContent({ className, ...props }: ComponentProps<typeof Tabs.Content>) {
  return <Tabs.Content {...props} className={cn('min-w-0 mt-4 space-y-3 focus-visible:outline-2 focus-visible:outline-ring focus-visible:outline-offset-2', className)}/>
}
