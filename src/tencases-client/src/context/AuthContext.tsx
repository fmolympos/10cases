import { createContext, useCallback, useContext, useEffect, useState } from 'react'
import { authApi } from '../api/auth'
import { post } from '../api/client'

interface TokenClaims {
  sub: string
  email: string
  tenantId: string
  tenantName: string
  agreementNumber: string   // stored as string in JWT, parse to int when needed
  departmentId?: string
  appRole: 'Employee' | 'Manager' | 'TenantAdmin' | 'SuperAdmin'
  fullName: string
  isImpersonating?: string
  exp: number
}

interface AuthState {
  user: TokenClaims | null
  isLoading: boolean
}

export type AppRole = 'Employee' | 'Manager' | 'TenantAdmin' | 'SuperAdmin'

/** The platform tenant never has real time-entry data — hide those features for it. */
export const PLATFORM_AGREEMENT_NUMBER = 100001

interface AuthContextValue extends AuthState {
  login: (email: string, password: string) => Promise<void>
  logout: () => Promise<void>
  switchTenant: (tenantId: string, tenantName: string) => Promise<void>
  exitTenant: () => void
  isManagerOrAbove: boolean
  /** True when the current token is scoped to the platform tenant (#100001). */
  isPlatformTenant: boolean
  isImpersonating: boolean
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

  const login = useCallback(async (email: string, password: string) => {
    const { accessToken, refreshToken } = await authApi.login(email, password)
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

  const assignableRoles: AppRole[] =
    state.user?.appRole === 'SuperAdmin'
      ? ['Employee', 'Manager', 'TenantAdmin', 'SuperAdmin']
      : ['Employee', 'Manager', 'TenantAdmin']

  return (
    <AuthContext.Provider value={{
      ...state,
      login, logout, switchTenant, exitTenant,
      isManagerOrAbove, isImpersonating, isPlatformTenant, assignableRoles,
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
