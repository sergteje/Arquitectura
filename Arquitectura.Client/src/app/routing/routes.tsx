import { Navigate, type RouteObject } from 'react-router-dom'
import { globalPath, scopedRoutes } from './navigation'
import { HomeRoute, OrganizationsRoute, WeatherRoute, ScopedModuleRoute } from './ModuleRoutes'
import { ProtectedRoute, LoginPage } from './AuthRoutes'

export function createApplicationRoutes(): RouteObject[] {
  return [
  { path: '/login', element: <LoginPage/> },
  { path: '/', element: <ProtectedRoute/>, children: [
    { index: true, element: <HomeRoute/> },
    { path: globalPath('organization').slice(1), element: <OrganizationsRoute/> },
    { path: globalPath('weather').slice(1), element: <WeatherRoute/> },
    { path: 'organizations/:organizationId', children: scopedRoutes.map(route =>
      route.id === 'overview'
        ? { index: true, element: <ScopedModuleRoute id={route.id}/> }
        : { path: route.segment, element: <ScopedModuleRoute id={route.id}/> }) },
    { path: '*', element: <Navigate to="/" replace/> },
  ]},
]
}
