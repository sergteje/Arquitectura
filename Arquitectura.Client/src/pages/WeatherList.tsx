import { useState } from 'react'
import { Edit2, Trash2, Thermometer, Cloud, Wind, Sun } from 'lucide-react'
import { toast } from 'sonner'
import { useTheme } from '@/lib/theme'
import { Button } from '@/components/ui/button'
import { DeleteDialog, PageHeader, StatsGrid } from '@/components/common'
import {
  DataGrid,
  DataGridFilters,
  DataGridPagination,
  DataGridTable,
  DataGridToolbar,
  useDataGridContext,
} from '@/components/data-grid'
import type { GridRow } from '@/components/data-grid'
import { useDeleteForecast } from '@/services/weatherApi'
import type { WeatherForecast } from '@/services/weatherApi'
import { weatherRendererRegistry } from '@/components/weather/weatherRendererRegistry'

interface WeatherListProps {
  onCreate: () => void
  onEdit: (forecast: WeatherForecast) => void
}

function toWeatherForecast(row: GridRow): WeatherForecast {
  const temperatureC = Number(row.TemperatureC)
  const safeTemperature = Number.isFinite(temperatureC) ? temperatureC : 0
  const rawDate = typeof row.Date === 'string' ? row.Date : ''
  return {
    id: Number(row.Id),
    date: rawDate.slice(0, 10),
    temperatureC: safeTemperature,
    temperatureF: Math.round((safeTemperature * 9) / 5 + 32),
    summary: typeof row.Summary === 'string' ? row.Summary : '',
  }
}

interface WeatherGridContentProps {
  onCreate: () => void
  onEdit: (forecast: WeatherForecast) => void
  onDelete: (id: number) => void
  isDark: boolean
}

function WeatherGridContent({ onCreate, onEdit, onDelete, isDark }: WeatherGridContentProps) {
  const grid = useDataGridContext()
  const items = grid.data?.items ?? []
  const temperatures = items
    .map((row) => Number(row.TemperatureC))
    .filter((temperature) => Number.isFinite(temperature))

  const stats = items.length > 0
    ? [
        { title: 'Total', value: grid.data?.totalCount ?? items.length, icon: Cloud },
        {
          title: 'Avg',
          value: `${Math.round(temperatures.reduce((acc, value) => acc + value, 0) / Math.max(temperatures.length, 1))}°C`,
          icon: Thermometer,
        },
        {
          title: 'Warmest',
          value: `${temperatures.length > 0 ? Math.max(...temperatures) : 0}°C`,
          icon: Sun,
        },
        {
          title: 'Coolest',
          value: `${temperatures.length > 0 ? Math.min(...temperatures) : 0}°C`,
          icon: Wind,
        },
      ]
    : []

  return (
    <div className="space-y-6">
      <PageHeader
        title="Weather Forecasts"
        description="Manage your weather data"
        actionLabel="Create"
        onAction={onCreate}
        isDark={isDark}
      />

      {!grid.isLoading && !grid.error && stats.length > 0 && (
        <StatsGrid stats={stats} isDark={isDark} />
      )}

      <div className="space-y-3">
        <DataGridToolbar bulkActions={(selection) => {
          const selected = selection.scope === 'rows' && selection.count === 1
            ? items.find((row, index) => grid.getRowId(row, index) === selection.rowIds[0])
            : undefined
          return selected ? (
            <Button type="button" variant="outline" size="sm" onClick={() => onEdit(toWeatherForecast(selected))}>
              Open selected forecast
            </Button>
          ) : null
        }} />
        <DataGridFilters />
        <DataGridTable
          onRowActivate={(row) => onEdit(toWeatherForecast(row))}
          actionsLabel="Actions"
          rowActions={(row) => {
            const forecast = toWeatherForecast(row)
            return (
              <div className="flex items-center justify-end gap-1">
                <Button
                  type="button"
                  variant="ghost"
                  size="icon"
                  aria-label="Edit"
                  title="Edit"
                  className="h-8 w-8 text-blue-600 hover:bg-slate-100 dark:text-blue-400 dark:hover:bg-white/10"
                  onClick={() => onEdit(forecast)}
                >
                  <Edit2 className="h-3.5 w-3.5" aria-hidden="true" />
                </Button>
                <Button
                  type="button"
                  variant="ghost"
                  size="icon"
                  name="delete"
                  aria-label="Delete"
                  title="Delete"
                  className="h-8 w-8 text-slate-500 hover:bg-red-50 hover:text-red-500 dark:text-slate-400 dark:hover:bg-red-500/10"
                  onClick={() => onDelete(forecast.id)}
                >
                  <Trash2 className="h-3.5 w-3.5" aria-hidden="true" />
                </Button>
              </div>
            )
          }}
          emptyTitle="No forecasts found"
          emptyDescription="Get started by creating your first forecast."
          emptyAction={(
            <Button type="button" variant="outline" size="sm" onClick={onCreate}>
              Create first forecast
            </Button>
          )}
        />
        <DataGridPagination />
      </div>
    </div>
  )
}

export function WeatherList({ onCreate, onEdit }: WeatherListProps) {
  const [deleteId, setDeleteId] = useState<number | null>(null)
  const deleteMutation = useDeleteForecast()
  const { resolvedTheme } = useTheme()
  const isDark = resolvedTheme === 'dark'

  const confirmDelete = () => {
    if (deleteId !== null) {
      deleteMutation.mutate(deleteId, {
        onSuccess: () => {
          toast.success('Forecast deleted')
          setDeleteId(null)
        },
        onError: () => {
          toast.error('Failed to delete')
          setDeleteId(null)
        },
      })
    }
  }

  return (
    <>
      <DataGrid tableKey="WeatherForecasts" renderers={weatherRendererRegistry}>
        <WeatherGridContent
          onCreate={onCreate}
          onEdit={onEdit}
          onDelete={setDeleteId}
          isDark={isDark}
        />
      </DataGrid>

      <DeleteDialog
        isOpen={deleteId !== null}
        isDark={isDark}
        isPending={deleteMutation.isPending}
        title="Delete forecast?"
        description="This action cannot be undone."
        confirmLabel="Delete"
        onOpenChange={(open) => !open && setDeleteId(null)}
        onConfirm={confirmDelete}
      />
    </>
  )
}
