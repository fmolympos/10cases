import { get, post } from './client'

export interface LoginResponse {
  accessToken: string
  refreshToken: string
}

export interface TenantOption {
  agreementNumber: number
  name: string
  role: string
}

export interface LoginResult {
  // Direct login (single tenant)
  accessToken?: string
  refreshToken?: string
  // Multi-tenant — user must pick
  requiresTenantSelection?: boolean
  tenants?: TenantOption[]
}

export const authApi = {
  myTenants: () => get<TenantOption[]>('/auth/my-tenants'),

  switchMyTenant: (agreementNumber: number) =>
    post<LoginResponse>(`/auth/switch-my-tenant/${agreementNumber}`),
  login: (email: string, password: string) =>
    post<LoginResult>('/auth/login', { email, password }),

  selectTenant: (email: string, password: string, agreementNumber: number) =>
    post<LoginResponse>('/auth/select-tenant', { email, password, agreementNumber }),

  logout: (refreshToken: string) =>
    post<void>('/auth/logout', { refreshToken }),

  refresh: (refreshToken: string) =>
    post<LoginResponse>('/auth/refresh', { refreshToken }),
}
