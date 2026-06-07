import { del, get, post, put } from './client'

// ── Salary part (catalogue) ──────────────────────────────────────────────────

export interface SalaryPartDto {
  id: string
  name: string
  costPrice: number
  salesPrice: number
  isActive: boolean
  createdAt: string
}

// ── Per-user assignment ──────────────────────────────────────────────────────

/** Returned by GET /salary-parts/user/{userId} — carries both defaults and overrides. */
export interface UserSalaryPartDto {
  salaryPartId: string
  name: string
  defaultCostPrice: number
  defaultSalesPrice: number
  /** The user's individual cost price (may differ from defaultCostPrice). */
  costPrice: number
  /** The user's individual sales price (may differ from defaultSalesPrice). */
  salesPrice: number
  isActive: boolean
}

export interface AssignmentItem {
  salaryPartId: string
  /** Omit to keep the salary part's default. */
  costPrice?: number
  /** Omit to keep the salary part's default. */
  salesPrice?: number
}

// ── API surface ──────────────────────────────────────────────────────────────

export const salaryPartsApi = {
  // Catalogue
  list:   ()                                          => get<SalaryPartDto[]>('/salary-parts'),
  get:    (id: string)                               => get<SalaryPartDto>(`/salary-parts/${id}`),
  create: (body: { name: string; costPrice: number; salesPrice: number }) =>
    post<SalaryPartDto>('/salary-parts', body),
  update: (id: string, body: { name: string; costPrice: number; salesPrice: number; isActive: boolean }) =>
    put<SalaryPartDto>(`/salary-parts/${id}`, body),
  delete: (id: string) => del(`/salary-parts/${id}`),

  // Per-user assignments
  getMy: () =>
    get<UserSalaryPartDto[]>('/salary-parts/my'),

  getForUser: (userId: string) =>
    get<UserSalaryPartDto[]>(`/salary-parts/user/${userId}`),

  setForUser: (userId: string, assignments: AssignmentItem[]) =>
    put<UserSalaryPartDto[]>(`/salary-parts/user/${userId}`, { assignments }),
}
