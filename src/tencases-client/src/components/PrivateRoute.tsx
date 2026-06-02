import { Navigate, Outlet } from 'react-router-dom'
import { useAuth } from '../context/AuthContext'

interface Props {
  managerOnly?: boolean
  superAdminOnly?: boolean
  tenantAdminOrAbove?: boolean
}

export default function PrivateRoute({
  managerOnly = false,
  superAdminOnly = false,
  tenantAdminOrAbove = false,
}: Props) {
  const { user, isLoading, isManagerOrAbove } = useAuth()

  if (isLoading) return null
  if (!user) return <Navigate to="/login" replace />

  if (superAdminOnly && user.appRole !== 'SuperAdmin')
    return <Navigate to="/time-entry" replace />

  if (tenantAdminOrAbove &&
      user.appRole !== 'TenantAdmin' && user.appRole !== 'SuperAdmin')
    return <Navigate to="/time-entry" replace />

  if (managerOnly && !isManagerOrAbove)
    return <Navigate to="/time-entry" replace />

  return <Outlet />
}
