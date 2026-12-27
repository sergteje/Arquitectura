import { useUiLocale, t } from '@/lib/uiText'
import { localizedError } from '@/lib/problem'
import { useLayoutEffect, useState } from 'react'
import { FormStatusMessage, type FormStatus } from '@/components/common'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import {
  Form,
  FormControl,
  FormField,
  FormItem,
  FormLabel,
  FormMessage,
} from '@/components/ui/form'
import { isWeatherConflict, isWeatherMissing, isWeatherVersion, useCreateForecast, useUpdateForecast, weatherApi } from '@/services/weatherApi'
import type { WeatherForecast, CreateForecastRequest } from '@/services/weatherApi'
import { Loader2, Calendar, Thermometer, Cloud } from 'lucide-react'
import { toast } from 'sonner'
import { useTheme } from '@/lib/theme'

const forecastSchema = z.object({
  date: z.string().min(1, 'i18n:weather.dateRequired'),
  temperatureC: z.number().min(-100, 'i18n:weather.temperatureRange').max(100, 'i18n:weather.temperatureRange'),
  summary: z.string().max(500, 'i18n:weather.summaryLimit').default(''),
})

type ForecastFormData = z.infer<typeof forecastSchema>

interface WeatherFormProps {
  forecast?: WeatherForecast | null
  onCancel: () => void
  onSuccess: () => void
  onStatusChange: (status: FormStatus) => void
}

export function WeatherForm({ forecast, onCancel, onSuccess, onStatusChange }: WeatherFormProps) {
  useUiLocale()
  const { resolvedTheme } = useTheme()
  const isDark = resolvedTheme === 'dark'
  const isEditing = !!forecast
  const createMutation = useCreateForecast()
  const updateMutation = useUpdateForecast()
  const [version, setVersion] = useState(forecast?.version ?? '')
  const [conflict, setConflict] = useState(isEditing && !isWeatherVersion(version))
  const [missing, setMissing] = useState(false)
  const [reloading, setReloading] = useState(false)
  const isPending = createMutation.isPending || updateMutation.isPending || reloading

  const form = useForm<ForecastFormData>({
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    resolver: zodResolver(forecastSchema) as any,
    defaultValues: {
      date: forecast?.date || new Date().toISOString().split('T')[0],
      temperatureC: forecast?.temperatureC ?? 20,
      summary: forecast?.summary ?? '',
    },
  })

  const { isDirty } = form.formState
  useLayoutEffect(() => {
    onStatusChange({ dirty: isDirty, saving: isPending })
  }, [isDirty, isPending, onStatusChange])

  const onSubmit = form.handleSubmit(async (data) => {
    if (isPending || conflict || missing || (isEditing && !isWeatherVersion(version))) return
    const requestData: CreateForecastRequest = {
      date: data.date,
      temperatureC: data.temperatureC,
      summary: data.summary,
    }

    if (isEditing && forecast) {
      updateMutation.mutate(
        { id: forecast.id, data: { ...requestData, expectedVersion: version } },
        {
          onSuccess: () => {
            toast.success(t('weather.updated'))
            form.reset()
            onSuccess()
          },
          onError: (error: Error) => {
            if (isWeatherConflict(error)) setConflict(true)
            if (isWeatherMissing(error)) setMissing(true)
            toast.error(t('weather.updateFailed'), {
              description: localizedError(error),
            })
          },
        }
      )
    } else {
      createMutation.mutate(requestData, {
        onSuccess: () => {
          toast.success(t('weather.created'))
          form.reset()
          onSuccess()
        },
        onError: (error: Error) => {
          toast.error(t('weather.createFailed'), {
            description: localizedError(error),
          })
        },
      })
    }
  })

  const reload = async () => {
    if (!forecast || isPending) return
    setReloading(true)
    try {
      const current = await weatherApi.get(forecast.id)
      // Explicit discard action; do not silently replace the user's draft on a conflict.
      form.reset({ date: current.date, temperatureC: current.temperatureC, summary: current.summary })
      setVersion(current.version)
      setConflict(false)
      setMissing(false)
    } catch (error) {
      if (isWeatherMissing(error)) {
        setMissing(true)
        setConflict(false)
      }
      toast.error(t('weather.reloadFailed'), { description: localizedError(error) })
    } finally {
      setReloading(false)
    }
  }

  return (
    <Form {...form}>
      <form onSubmit={onSubmit} className="space-y-5">
        <fieldset disabled={isPending} className="space-y-5">
        <FormField
          control={form.control}
          name="date"
          render={({ field }) => (
            <FormItem>
              <FormLabel className={isDark ? 'text-slate-300' : 'text-slate-700'}>
                <Calendar className="h-4 w-4 mr-2 inline" />{t('weather.date')}
              </FormLabel>
              <FormControl>
                <Input 
                  type="date" 
                  {...field} 
                  className={`${
                    isDark 
                      ? 'bg-slate-800 border-slate-600 text-white placeholder:text-slate-500 focus:border-blue-500' 
                      : 'bg-slate-50 border-slate-300 text-slate-900 placeholder:text-slate-400 focus:border-blue-500'
                  }`}
                />
              </FormControl>
              <FormMessage />
            </FormItem>
          )}
        />

        <FormField
          control={form.control}
          name="temperatureC"
          render={({ field }) => (
            <FormItem>
              <FormLabel className={isDark ? 'text-slate-300' : 'text-slate-700'}>
                <Thermometer className="h-4 w-4 mr-2 inline" />{t('weather.temperature')}
              </FormLabel>
              <FormControl>
                <Input
                  type="number"
                  value={field.value ?? ''}
                  onChange={(e) => field.onChange(e.target.value === '' ? 0 : Number(e.target.value))}
                  className={`${
                    isDark 
                      ? 'bg-slate-800 border-slate-600 text-white placeholder:text-slate-500 focus:border-blue-500' 
                      : 'bg-slate-50 border-slate-300 text-slate-900 placeholder:text-slate-400 focus:border-blue-500'
                  }`}
                />
              </FormControl>
              <FormMessage />
            </FormItem>
          )}
        />

        <FormField
          control={form.control}
          name="summary"
          render={({ field }) => (
            <FormItem>
              <FormLabel className={isDark ? 'text-slate-300' : 'text-slate-700'}>
                <Cloud className="h-4 w-4 mr-2 inline" />{t('weather.summary')}
              </FormLabel>
              <FormControl>
                <Input
                  type="text"
                  placeholder={t('weather.summaryPlaceholder')}
                  {...field}
                  className={`${
                    isDark 
                      ? 'bg-slate-800 border-slate-600 text-white placeholder:text-slate-500 focus:border-blue-500' 
                      : 'bg-slate-50 border-slate-300 text-slate-900 placeholder:text-slate-400 focus:border-blue-500'
                  }`}
                />
              </FormControl>
              <FormMessage />
            </FormItem>
          )}
        />

        </fieldset>
        <FormStatusMessage dirty={isDirty} saving={isPending} />
        {missing && (
          <p className="rounded-md border border-amber-500 p-3" role="alert">{t('weather.missingDraft')}</p>
        )}
        {conflict && !missing && (
          <div className="space-y-2 rounded-md border border-amber-500 p-3" role="alert">
            <p>{t('weather.conflictDraft')}</p>
            <Button type="button" variant="outline" disabled={isPending} onClick={() => void reload()}>
              {t('weather.discardAndReload')}
            </Button>
          </div>
        )}
        <div className="flex gap-3 pt-3">
          <Button 
            type="submit" 
            disabled={isPending || conflict || missing} 
            className="flex-1 bg-blue-600 hover:bg-blue-700 text-white border-0"
          >
            {isPending && <Loader2 className="mr-2 h-4 w-4 animate-spin" />}
            {isEditing ? t('weather.update') : t('weather.create')}
          </Button>
          <Button 
            type="button" 
            variant="outline" 
            onClick={onCancel} 
            disabled={isPending}
            className={isDark ? 'border-slate-600 hover:bg-slate-800 text-white' : ''}
          >{t('common.cancel')}
          </Button>
        </div>
      </form>
    </Form>
  )
}