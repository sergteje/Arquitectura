import { Card, CardHeader, CardTitle, CardContent } from '@/components/ui/card'

interface StatsGridProps {
  stats: Array<{
    title: string
    value: string | number
    icon: React.ElementType
  }>
  isDark: boolean
}

export function StatsGrid({ stats }: StatsGridProps) {
  return (
    <div className="grid min-w-0 grid-cols-1 sm:grid-cols-[repeat(auto-fit,minmax(min(100%,10rem),1fr))] gap-3 sm:gap-4">
      {stats.map((stat, index) => (
        <Card key={index} className="flex min-w-0 flex-col shadow-sm">
          <CardHeader className="flex flex-1 flex-row items-start justify-between gap-2 space-y-0 p-4 pb-2">
            <CardTitle className="min-w-0 break-words text-sm font-medium leading-snug text-muted-foreground">
              {stat.title}
            </CardTitle>
            <stat.icon className="h-4 w-4 shrink-0 text-primary" aria-hidden="true" />
          </CardHeader>
          <CardContent className="px-4 pb-4">
            <div className="break-words text-2xl font-semibold tabular-nums text-card-foreground">
              {stat.value}
            </div>
          </CardContent>
        </Card>
      ))}
    </div>
  )
}
