import { useEffect } from 'react'
import { createBrowserRouter, RouterProvider } from 'react-router-dom'
import { createApplicationRoutes } from '@/app/routing/routes'
import { observeAccountSwitch } from '@/app/routing/sessionNavigation'

const router = createBrowserRouter(createApplicationRoutes())

export default function App() {
  useEffect(() => observeAccountSwitch(() => { void router.navigate('/', { replace: true }) }), [])
  return <RouterProvider router={router}/>
}
