import { useEffect, useRef, useState } from 'react'
import { NavLink, Outlet, useNavigate } from 'react-router-dom'
import { authApi, type TenantOption } from '../api/auth'
import { useAuth } from '../context/AuthContext'
import styles from './Layout.module.css'

export default function Layout() {
  const { user, logout, exitTenant, switchMyTenant, isManagerOrAbove, isImpersonating, isPlatformTenant } = useAuth()
  const isSuperAdmin = user?.appRole === 'SuperAdmin'
  const navigate = useNavigate()

  // ── Tenant switcher state ─────────────────────────────────────────────────
  const [tenants,        setTenants]        = useState<TenantOption[] | null>(null)
  const [switchOpen,     setSwitchOpen]     = useState(false)
  const [switchLoading,  setSwitchLoading]  = useState(false)
  const [switching,      setSwitching]      = useState<number | null>(null)
  const dropdownRef = useRef<HTMLDivElement>(null)

  // Load other tenants lazily when the switcher is opened
  async function openSwitcher() {
    setSwitchOpen(o => !o)
    if (!tenants) {
      setSwitchLoading(true)
      try {
        const list = await authApi.myTenants()
        setTenants(list)
      } catch { setTenants([]) }
      finally { setSwitchLoading(false) }
    }
  }

  // Close on outside click
  useEffect(() => {
    function handleClick(e: MouseEvent) {
      if (dropdownRef.current && !dropdownRef.current.contains(e.target as Node))
        setSwitchOpen(false)
    }
    document.addEventListener('mousedown', handleClick)
    return () => document.removeEventListener('mousedown', handleClick)
  }, [])

  async function handleSwitchTenant(agreementNumber: number) {
    setSwitching(agreementNumber)
    try {
      await switchMyTenant(agreementNumber)
      setSwitchOpen(false)
      setTenants(null)      // reset so it re-fetches for the new tenant
      navigate('/')
    } catch { /* error shown by global handler */ }
    finally { setSwitching(null) }
  }

  // Other tenants (exclude current)
  const currentAgreementNumber = parseInt(user?.agreementNumber ?? '0', 10)
  const otherTenants = tenants?.filter(t => t.agreementNumber !== currentAgreementNumber) ?? []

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
          <div className={styles.tenantBadgeWrap} ref={dropdownRef}>
            <button
              className={styles.tenantBadge}
              onClick={openSwitcher}
              title="Switch tenant"
            >
              <span className={styles.tenantBadgeName}>{user.tenantName}</span>
              <span className={styles.tenantBadgeBottom}>
                <span className={styles.tenantBadgeNumber}>#{user.agreementNumber}</span>
                {/* show chevron only if we know there are multiple tenants or haven't checked yet */}
                <span className={styles.tenantChevron}>⌄</span>
              </span>
            </button>

            {switchOpen && (
              <div className={styles.tenantDropdown}>
                <p className={styles.tenantDropdownTitle}>Switch workspace</p>
                {switchLoading && <p className={styles.tenantDropdownLoading}>Loading…</p>}
                {!switchLoading && otherTenants.length === 0 && (
                  <p className={styles.tenantDropdownEmpty}>No other workspaces</p>
                )}
                {otherTenants.map(t => (
                  <button
                    key={t.agreementNumber}
                    className={styles.tenantDropdownItem}
                    disabled={switching === t.agreementNumber}
                    onClick={() => handleSwitchTenant(t.agreementNumber)}
                  >
                    <span className={styles.tenantDropdownName}>{t.name}</span>
                    <span className={styles.tenantDropdownNum}>#{t.agreementNumber}</span>
                    {switching === t.agreementNumber && <span> …</span>}
                  </button>
                ))}
              </div>
            )}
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
              <li>
                <NavLink to="/cases" className={({ isActive }) => isActive ? styles.active : ''}>
                  Cases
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
              <li>
                <NavLink to="/employee-types" className={({ isActive }) => isActive ? styles.active : ''}>
                  Employee types
                </NavLink>
              </li>
              <li>
                <NavLink to="/salary-parts" className={({ isActive }) => isActive ? styles.active : ''}>
                  Salary parts
                </NavLink>
              </li>
              <li>
                <NavLink to="/salary-parts/assignments" className={({ isActive }) => isActive ? styles.active : ''}>
                  Assignments
                </NavLink>
              </li>
            </>
          )}
          {/* SuperAdmin sees admin pages when impersonating a tenant */}
          {isSuperAdmin && isImpersonating && (
            <>
              <li className={styles.navDivider} />
              <li>
                <NavLink to="/employee-types" className={({ isActive }) => isActive ? styles.active : ''}>
                  Employee types
                </NavLink>
              </li>
              <li>
                <NavLink to="/salary-parts" className={({ isActive }) => isActive ? styles.active : ''}>
                  Salary parts
                </NavLink>
              </li>
              <li>
                <NavLink to="/salary-parts/assignments" className={({ isActive }) => isActive ? styles.active : ''}>
                  Assignments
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
