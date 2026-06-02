import { get, post } from './client'

export interface TenantSummary {
  id: string
  name: string
  slug: string
  agreementNumber: number
  isActive: boolean
  createdAt: string
}

export const tenantsApi = {
  list: () => get<TenantSummary[]>('/tenants'),

  getById: (id: string) => get<TenantSummary>(`/tenants/${id}`),

  create: (body: {
    companyName: string
    adminName: string
    adminEmail: string
    adminPassword: string
  }) => post<TenantSummary>('/tenants', body),

  toggleActive: (id: string) =>
    post<{ id: string; isActive: boolean }>(`/tenants/${id}/toggle-active`),
}
