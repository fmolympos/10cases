import { Navigate, Outlet } from 'react-router-dom'
import { useAuth } from '../context/AuthContext'

interface Props {
  managerOnly?: boolean
  superAdminOnly?: boolean
  tenantAdminOrAbove?: boolean
  /** Block platform-tenant users — redirect them to their admin home. */
  notPlatformTenant?: boolean
}

export default function PrivateRoute({
  managerOnly = false,
  superAdminOnly = false,
  tenantAdminOrAbove = false,
  notPlatformTenant = false,
}: Props) {
  const { user, isLoading, isManagerOrAbove, isPlatformTenant } = useAuth()

  if (isLoading) return null
  if (!user) return <Navigate to="/login" replace />

  if (superAdminOnly && user.appRole !== 'SuperAdmin')
    return <Navigate to="/" replace />

  if (tenantAdminOrAbove &&
      user.appRole !== 'TenantAdmin' && user.appRole !== 'SuperAdmin')
    return <Navigate to="/" replace />

  if (managerOnly && !isManagerOrAbove)
    return <Navigate to="/" replace />

  // Platform tenant has no time-entry features — send them to their admin home
  if (notPlatformTenant && isPlatformTenant) {
    const home = user.appRole === 'SuperAdmin'
      ? '/tenants'
      : `/tenants/${user.tenantId}/users`
    return <Navigate to={home} replace />
  }

  return <Outlet />
}
