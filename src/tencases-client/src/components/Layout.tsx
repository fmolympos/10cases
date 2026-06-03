import { NavLink, Outlet, useNavigate } from 'react-router-dom'
import { useAuth } from '../context/AuthContext'
import styles from './Layout.module.css'

export default function Layout() {
  const { user, logout, exitTenant, isManagerOrAbove, isImpersonating, isPlatformTenant } = useAuth()
  const isSuperAdmin = user?.appRole === 'SuperAdmin'
  const navigate = useNavigate()

  async function handleLogout() {
    await logout()
    navigate('/login')
  }

  function handleExitTenant() {
    exitTenant()
    navigate('/tenants')
  }

  return (
    <div className={styles.shell}>
      <nav className={styles.sidebar}>
        <div className={styles.logo}>10Cases</div>

        {user && (
          <div className={styles.tenantBadge}>
            <span className={styles.tenantBadgeName}>{user.tenantName}</span>
            <span className={styles.tenantBadgeNumber}>#{user.agreementNumber}</span>
          </div>
        )}

        <ul className={styles.nav}>
          {/* Time-entry features are not available in the platform tenant */}
          {!isPlatformTenant && (
            <>
              <li>
                <NavLink to="/time-entry" className={({ isActive }) => isActive ? styles.active : ''}>
                  Time registration
                </NavLink>
              </li>
              <li>
                <NavLink to="/my-submissions" className={({ isActive }) => isActive ? styles.active : ''}>
                  My periods
                </NavLink>
              </li>
              {isManagerOrAbove && (
                <>
                  <li>
                    <NavLink to="/approval-queue" className={({ isActive }) => isActive ? styles.active : ''}>
                      Approval
                    </NavLink>
                  </li>
                  <li>
                    <NavLink to="/reports" className={({ isActive }) => isActive ? styles.active : ''}>
                      Reports
                    </NavLink>
                  </li>
                </>
              )}
            </>
          )}
          {user?.appRole === 'TenantAdmin' && !isImpersonating && (
            <>
              <li className={styles.navDivider} />
              <li>
                <NavLink
                  to={`/tenants/${user.tenantId}/users`}
                  className={({ isActive }) => isActive ? styles.active : ''}
                >
                  Brugerstyring
                </NavLink>
              </li>
            </>
          )}
          {isSuperAdmin && !isImpersonating && (
            <>
              <li className={styles.navDivider} />
              <li>
                <NavLink to="/tenants" className={({ isActive }) => isActive ? styles.active : ''}>
                  Tenants
                </NavLink>
              </li>
            </>
          )}
        </ul>

        <div className={styles.userArea}>
          <span className={styles.userName}>{user?.fullName}</span>
          <span className={styles.userRole}>{user?.appRole}</span>
          <button onClick={handleLogout} className={styles.logoutBtn}>Log ud</button>
        </div>
      </nav>

      <main className={styles.content}>
        {/* Impersonation banner — shown when SuperAdmin has switched tenant */}
        {isImpersonating && (
          <div className={styles.impersonationBanner}>
            <div className={styles.bannerLeft}>
              <span className={styles.bannerIcon}>👁</span>
              <span>
                Du ser som tenant:{' '}
                <strong>{user?.tenantName}</strong>
              </span>
            </div>
            <button className={styles.exitBtn} onClick={handleExitTenant}>
              ← Tilbage til Super Admin
            </button>
          </div>
        )}
        <div className={styles.pageArea}>
          <div className={styles.tenantHeader}>
            <div className={styles.tenantHeaderLeft}>
              <span className={styles.tenantHeaderName}>{user?.tenantName}</span>
              <span className={styles.tenantHeaderNumber}>Aftalenr. {user?.agreementNumber}</span>
            </div>
            <div className={styles.tenantHeaderRight}>
              <span className={styles.tenantHeaderUser}>{user?.fullName}</span>
            </div>
          </div>
          <div className={styles.pageContent}>
            <Outlet />
          </div>
        </div>
      </main>
    </div>
  )
}
