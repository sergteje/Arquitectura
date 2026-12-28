import { Navigate, type RouteObject } from 'react-router-dom'
import { globalPath, globalRoutes, scopedRoutes } from './navigation'
import { HomeRoute, OrganizationsRoute, WeatherRoute, ScopedModuleRoute } from './ModuleRoutes'
import { ComponentSuite } from '@/modules/laboratory'
import { ProtectedRoute, LoginPage } from './AuthRoutes'

export function createApplicationRoutes(): RouteObject[] {
  return [
  { path: '/login', element: <LoginPage/> },
  { path: '/', element: <ProtectedRoute/>, children: [
    { index: true, element: <HomeRoute/> },
    { path: globalPath('organization').slice(1), element: <OrganizationsRoute/> },
    { path: globalPath('weather').slice(1), element: <WeatherRoute/> },
    { path: globalPath('components').slice(1), element: <ComponentSuite contextRoutes={globalRoutes.filter(route => route.id === 'home' || route.id === 'components')}/> },
    { path: 'organizations/:organizationId', children: scopedRoutes.map(route =>
      route.id === 'overview'
        ? { index: true, element: <ScopedModuleRoute id={route.id}/> }
        : { path: route.segment, element: <ScopedModuleRoute id={route.id}/> }) },
    { path: '*', element: <Navigate to="/" replace/> },
  ]},
]
}
