import { useMutation, useQueryClient } from '@tanstack/react-query'
import { API_BASE } from '@/lib/constants'
import { useAuthStore } from '@/stores/authStore'

import { problemMessage } from '@/lib/problem'

async function ensureOk(res: Response, fallback: string): Promise<void> {
  if (res.ok) return
  const problem = await res.json().catch(() => null)
  throw new Error(problemMessage(problem, fallback))
}

// Types
export interface WeatherForecast {
  id: number
  date: string
  temperatureC: number
  temperatureF: number
  summary: string
}

export interface CreateForecastRequest {
  date: string
  temperatureC: number
  summary: string
}

// API functions
export const weatherApi = {
  create: async (data: CreateForecastRequest): Promise<WeatherForecast> => {
    const accessToken = useAuthStore.getState().accessToken
    const res = await fetch(`${API_BASE}/api/weatherforecast`, {
      method: 'POST',
      headers: { 
        'Content-Type': 'application/json',
        ...(accessToken ? { 'Authorization': `Bearer ${accessToken}` } : {})
      },
      body: JSON.stringify(data),
    })
    await ensureOk(res, 'Failed to create forecast')
    return res.json()
  },

  update: async (id: number, data: CreateForecastRequest): Promise<WeatherForecast> => {
    const accessToken = useAuthStore.getState().accessToken
    const res = await fetch(`${API_BASE}/api/weatherforecast/${id}`, {
      method: 'PUT',
      headers: { 
        'Content-Type': 'application/json',
        ...(accessToken ? { 'Authorization': `Bearer ${accessToken}` } : {})
      },
      body: JSON.stringify(data),
    })
    await ensureOk(res, 'Failed to update forecast')
    return res.json()
  },

  delete: async (id: number): Promise<void> => {
    const accessToken = useAuthStore.getState().accessToken
    const res = await fetch(`${API_BASE}/api/weatherforecast/${id}`, {
      method: 'DELETE',
      headers: accessToken ? { 'Authorization': `Bearer ${accessToken}` } : {},
    })
    await ensureOk(res, 'Failed to delete forecast')
  },
}

// Hooks
export function useCreateForecast() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (data: CreateForecastRequest) => weatherApi.create(data),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['grids', 'WeatherForecasts', 'data'] })
    },
  })
}

export function useUpdateForecast() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, data }: { id: number; data: CreateForecastRequest }) =>
      weatherApi.update(id, data),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['grids', 'WeatherForecasts', 'data'] })
    },
  })
}

export function useDeleteForecast() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: number) => weatherApi.delete(id),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['grids', 'WeatherForecasts', 'data'] })
    },
  })
}
