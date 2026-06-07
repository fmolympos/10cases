import { createContext, useCallback, useContext, useEffect, useState } from 'react'
import { authApi, type TenantOption } from '../api/auth'
import { post } from '../api/client'

interface TokenClaims {
  sub: string
  email: string
  tenantId: string
  tenantName: string
  agreementNumber: string   // stored as string in JWT, parse to int when needed
  /** JSON array of dept GUIDs: '["id1","id2"]' */
  departmentId?: string
  appRole: 'Employee' | 'Manager' | 'TenantAdmin' | 'SuperAdmin'
  fullName: string
  isImpersonating?: string
  exp: number
}

/** Parse the departmentId JWT claim (JSON array) into a string array. */
function parseDepartmentIds(raw?: string): string[] {
  if (!raw) return []
  try { return JSON.parse(raw) as string[] }
  catch { return raw ? [raw] : [] }   // backward compat: single Guid string
}

interface AuthState {
  user: TokenClaims | null
  isLoading: boolean
}

export type AppRole = 'Employee' | 'Manager' | 'TenantAdmin' | 'SuperAdmin'

/** The platform tenant never has real time-entry data — hide those features for it. */
export const PLATFORM_AGREEMENT_NUMBER = 100001

interface AuthContextValue extends AuthState {
  /**
   * Returns null on success (single tenant or already selected).
   * Returns TenantOption[] when the user has multiple tenants and must pick one.
   */
  login: (email: string, password: string) => Promise<TenantOption[] | null>
  selectTenant: (email: string, password: string, agreementNumber: number) => Promise<void>
  switchMyTenant: (agreementNumber: number) => Promise<void>
  logout: () => Promise<void>
  switchTenant: (tenantId: string, tenantName: string) => Promise<void>
  exitTenant: () => void
  isManagerOrAbove: boolean
  /** True when the current token is scoped to the platform tenant (#100001). */
  isPlatformTenant: boolean
  isImpersonating: boolean
  /** All department IDs the user belongs to (parsed from JWT). */
  departmentIds: string[]
  /** Roles the current user is allowed to assign to others */
  assignableRoles: AppRole[]
}

const AuthContext = createContext<AuthContextValue | null>(null)

const ACCESS_KEY  = 'accessToken'
const REFRESH_KEY = 'refreshToken'
const ORIG_KEY    = 'originalAccessToken' // saved while impersonating

function parseJwt(token: string): TokenClaims {
  const payload = token.split('.')[1]
  return JSON.parse(atob(payload.replace(/-/g, '+').replace(/_/g, '/')))
}

function isTokenValid(claims: TokenClaims): boolean {
  return claims.exp * 1000 > Date.now()
}

export function AuthProvider({ children }: { children: React.ReactNode }) {
  const [state, setState] = useState<AuthState>({ user: null, isLoading: true })

  useEffect(() => {
    const token = localStorage.getItem(ACCESS_KEY)
    if (token) {
      try {
        const claims = parseJwt(token)
        if (isTokenValid(claims)) {
          setState({ user: claims, isLoading: false })
          return
        }
      } catch { /* fall through */ }
    }
    localStorage.removeItem(ACCESS_KEY)
    localStorage.removeItem(REFRESH_KEY)
    localStorage.removeItem(ORIG_KEY)
    setState({ user: null, isLoading: false })
  }, [])

  const login = useCallback(async (email: string, password: string): Promise<TenantOption[] | null> => {
    const result = await authApi.login(email, password)
    if (result.requiresTenantSelection && result.tenants) {
      // Caller must show tenant picker, then call selectTenant
      return result.tenants
    }
    const { accessToken, refreshToken } = result as { accessToken: string; refreshToken: string }
    localStorage.setItem(ACCESS_KEY, accessToken)
    localStorage.setItem(REFRESH_KEY, refreshToken)
    setState({ user: parseJwt(accessToken), isLoading: false })
    return null
  }, [])

  const selectTenant = useCallback(async (
    email: string, password: string, agreementNumber: number
  ) => {
    const { accessToken, refreshToken } = await authApi.selectTenant(email, password, agreementNumber)
    localStorage.setItem(ACCESS_KEY, accessToken)
    localStorage.setItem(REFRESH_KEY, refreshToken)
    setState({ user: parseJwt(accessToken), isLoading: false })
  }, [])

  const logout = useCallback(async () => {
    const refreshToken = localStorage.getItem(REFRESH_KEY) ?? ''
    await authApi.logout(refreshToken).catch(() => {})
    localStorage.removeItem(ACCESS_KEY)
    localStorage.removeItem(REFRESH_KEY)
    localStorage.removeItem(ORIG_KEY)
    setState({ user: null, isLoading: false })
  }, [])

  const switchMyTenant = useCallback(async (agreementNumber: number) => {
    const { accessToken, refreshToken } = await authApi.switchMyTenant(agreementNumber)
    localStorage.setItem(ACCESS_KEY, accessToken)
    localStorage.setItem(REFRESH_KEY, refreshToken)
    localStorage.removeItem(ORIG_KEY)  // clear any impersonation state
    setState({ user: parseJwt(accessToken), isLoading: false })
  }, [])

  const switchTenant = useCallback(async (tenantId: string, tenantName: string) => {
    const { accessToken } = await post<{ accessToken: string; tenantName: string }>(
      `/auth/switch-tenant/${tenantId}`
    )
    // Save original token so we can restore it on exit
    const current = localStorage.getItem(ACCESS_KEY)!
    localStorage.setItem(ORIG_KEY, current)
    localStorage.setItem(ACCESS_KEY, accessToken)
    setState({ user: parseJwt(accessToken), isLoading: false })
  }, [])

  const exitTenant = useCallback(() => {
    const orig = localStorage.getItem(ORIG_KEY)
    if (!orig) return
    localStorage.setItem(ACCESS_KEY, orig)
    localStorage.removeItem(ORIG_KEY)
    setState({ user: parseJwt(orig), isLoading: false })
  }, [])

  const isManagerOrAbove =
    state.user?.appRole === 'Manager' ||
    state.user?.appRole === 'TenantAdmin' ||
    state.user?.appRole === 'SuperAdmin'

  const isImpersonating = state.user?.isImpersonating === 'true'

  const isPlatformTenant =
    parseInt(state.user?.agreementNumber ?? '0', 10) === PLATFORM_AGREEMENT_NUMBER

  const departmentIds = parseDepartmentIds(state.user?.departmentId)

  const assignableRoles: AppRole[] =
    state.user?.appRole === 'SuperAdmin'
      ? ['Employee', 'Manager', 'TenantAdmin', 'SuperAdmin']
      : ['Employee', 'Manager', 'TenantAdmin']

  return (
    <AuthContext.Provider value={{
      ...state,
      login, selectTenant, switchMyTenant, logout, switchTenant, exitTenant,
      isManagerOrAbove, isImpersonating, isPlatformTenant, departmentIds, assignableRoles,
    }}>
      {children}
    </AuthContext.Provider>
  )
}

export function useAuth() {
  const ctx = useContext(AuthContext)
  if (!ctx) throw new Error('useAuth must be used inside AuthProvider')
  return ctx
}
