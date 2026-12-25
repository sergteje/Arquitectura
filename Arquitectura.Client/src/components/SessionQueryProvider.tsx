import { useEffect, useState, type ReactNode } from 'react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { useAuthStore } from '@/stores/authStore'

function SessionQueryClient({ epoch, children }: { epoch: number; children: ReactNode }) {
  const [client] = useState(() => new QueryClient({
    defaultOptions: {
      queries: {
        staleTime: 30_000,
        retry: 1,
        refetchOnWindowFocus: true,
        refetchOnMount: true,
      },
    },
  }))

  useEffect(() => useAuthStore.subscribe((state) => {
    if (state.sessionEpoch !== epoch) {
      void client.cancelQueries()
      client.clear()
    }
  }), [client, epoch])

  return <QueryClientProvider client={client}>{children}</QueryClientProvider>
}

export function SessionQueryProvider({ children }: { children: ReactNode }) {
  const epoch = useAuthStore((state) => state.sessionEpoch)
  return <SessionQueryClient key={epoch} epoch={epoch}>{children}</SessionQueryClient>
}
