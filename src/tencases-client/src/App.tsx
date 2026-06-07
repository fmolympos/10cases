import { Navigate, Route, Routes } from 'react-router-dom'
import { useAuth, PLATFORM_AGREEMENT_NUMBER } from './context/AuthContext'
import Layout from './components/Layout'
import PrivateRoute from './components/PrivateRoute'
import Login from './pages/Login'
import TimeEntry from './pages/TimeEntry'
import MySubmissions from './pages/MySubmissions'
import ApprovalQueue from './pages/ApprovalQueue'
import Reports from './pages/Reports'
import Cases from './pages/Cases'
import SalaryParts from './pages/SalaryParts'
import SalaryPartAssignments from './pages/SalaryPartAssignments'
import EmployeeTypes from './pages/EmployeeTypes'
import Tenants from './pages/Tenants'
import TenantUsers from './pages/TenantUsers'

export default function App() {
  const { isLoading, user, isPlatformTenant } = useAuth()
  if (isLoading) return null

  // Default landing page depends on tenant context
  const defaultRoute = isPlatformTenant
    ? user?.appRole === 'SuperAdmin'
      ? '/tenants'
      : `/tenants/${user?.tenantId}/users`
    : '/time-entry'

  return (
    <Routes>
      <Route path="/login" element={<Login />} />

      <Route element={<PrivateRoute />}>
        <Route element={<Layout />}>

          {/* ── Time-entry features — hidden for platform tenant ─────────── */}
          <Route element={<PrivateRoute notPlatformTenant />}>
            <Route path="/time-entry"     element={<TimeEntry />} />
            <Route path="/my-submissions" element={<MySubmissions />} />
            <Route path="/cases"          element={<Cases />} />
          </Route>

          <Route element={<PrivateRoute managerOnly notPlatformTenant />}>
            <Route path="/approval-queue" element={<ApprovalQueue />} />
            <Route path="/reports"        element={<Reports />} />
          </Route>

          {/* ── Admin features ───────────────────────────────────────────── */}
          <Route element={<PrivateRoute superAdminOnly />}>
            <Route path="/tenants" element={<Tenants />} />
          </Route>

          <Route element={<PrivateRoute tenantAdminOrAbove />}>
            <Route path="/tenants/:tenantId/users" element={<TenantUsers />} />
            <Route path="/salary-parts" element={<SalaryParts />} />
            <Route path="/salary-parts/assignments" element={<SalaryPartAssignments />} />
            <Route path="/employee-types" element={<EmployeeTypes />} />
          </Route>

          <Route path="/" element={<Navigate to={defaultRoute} replace />} />
        </Route>
      </Route>

      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  )
}
