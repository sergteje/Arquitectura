import { Navigate } from 'react-router-dom'
import { Login, useAuthStore } from '@/modules/auth'
import { AuthenticatedShell } from '@/app/shell/AuthenticatedShell'
import { acceptLoginDestination, authenticatedLoginDestination } from './startupIntent'

export function ProtectedRoute() {
  const isAuthenticated = useAuthStore(state => state.isAuthenticated)
  const epoch = useAuthStore(state => state.sessionEpoch)
  if (!isAuthenticated) return <Navigate to="/login" replace/>
  return <AuthenticatedShell key={epoch}/>
}

export function LoginPage() {
  const isAuthenticated = useAuthStore(state => state.isAuthenticated)
  const epoch = useAuthStore(state => state.sessionEpoch)
  if (isAuthenticated) return <Navigate to={authenticatedLoginDestination(epoch)} replace/>
  return <Login destinationOnAuthentication={mode => acceptLoginDestination(mode, epoch)}/>
}

