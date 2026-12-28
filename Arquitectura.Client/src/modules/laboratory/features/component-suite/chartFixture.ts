/** Fixed, local demo only. Never infer totals from a paginated API/grid. */
const months = [
  { month: '2026-01', currentCents: 2_150_000, priorCents: 1_890_000, digital: 24, assisted: 18, completed: 35 },
  { month: '2026-02', currentCents: 2_480_000, priorCents: 2_170_000, digital: 33, assisted: 17, completed: 44 },
  { month: '2026-03', currentCents: 2_340_000, priorCents: 2_210_000, digital: 27, assisted: 20, completed: 40 },
  { month: '2026-04', currentCents: 3_210_000, priorCents: 2_520_000, digital: 46, assisted: 18, completed: 58 },
  { month: '2026-05', currentCents: 2_995_000, priorCents: 2_780_000, digital: 42, assisted: 16, completed: 54 },
  { month: '2026-06', currentCents: 3_725_000, priorCents: 3_100_000, digital: 55, assisted: 21, completed: 70 },
] as const

export type ChartPeriod = 3 | 6
export type ChartState = 'success' | 'loading' | 'empty' | 'error'

export function chartFixture(period: ChartPeriod) {
  const rows = months.slice(-period).map(row => ({ ...row, total: row.digital + row.assisted,
    completionRate: row.completed / (row.digital + row.assisted) }))
  const totals = rows.reduce((acc, row) => ({ currentCents: acc.currentCents + row.currentCents,
    priorCents: acc.priorCents + row.priorCents, digital: acc.digital + row.digital,
    assisted: acc.assisted + row.assisted, completed: acc.completed + row.completed }),
  { currentCents: 0, priorCents: 0, digital: 0, assisted: 0, completed: 0 })
  const count = totals.digital + totals.assisted
  return { rows, totals, count, completionRate: totals.completed / count,
    changeRate: (totals.currentCents - totals.priorCents) / totals.priorCents }
}
