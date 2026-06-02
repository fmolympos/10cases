import { Navigate, Route, Routes } from 'react-router-dom'
import { useAuth } from './context/AuthContext'
import Layout from './components/Layout'
import PrivateRoute from './components/PrivateRoute'
import Login from './pages/Login'
import TimeEntry from './pages/TimeEntry'
import MySubmissions from './pages/MySubmissions'
import ApprovalQueue from './pages/ApprovalQueue'
import Reports from './pages/Reports'
import Tenants from './pages/Tenants'
import TenantUsers from './pages/TenantUsers'

export default function App() {
  const { isLoading } = useAuth()
  if (isLoading) return null

  return (
    <Routes>
      <Route path="/login" element={<Login />} />

      <Route element={<PrivateRoute />}>
        <Route element={<Layout />}>
          <Route path="/time-entry" element={<TimeEntry />} />
          <Route path="/my-submissions" element={<MySubmissions />} />
          <Route element={<PrivateRoute managerOnly />}>
            <Route path="/approval-queue" element={<ApprovalQueue />} />
            <Route path="/reports" element={<Reports />} />
          </Route>
          <Route element={<PrivateRoute superAdminOnly />}>
            <Route path="/tenants" element={<Tenants />} />
          </Route>
          {/* TenantAdmin can reach their own tenant's users; SuperAdmin can reach any */}
          <Route element={<PrivateRoute tenantAdminOrAbove />}>
            <Route path="/tenants/:tenantId/users" element={<TenantUsers />} />
          </Route>
          <Route path="/" element={<Navigate to="/time-entry" replace />} />
        </Route>
      </Route>

      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  )
}
