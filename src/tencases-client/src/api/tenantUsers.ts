import { del, get, post, put } from './client'

export type UserRole = 'Employee' | 'Manager' | 'TenantAdmin' | 'SuperAdmin'
export type ApprovalCycle = 'Weekly' | 'Monthly'
export type EntryMethod = 'Daily' | 'WeeklyTimesheet'

export interface DeptRef { id: string; name: string }

export interface UserDto {
  id: string
  fullName: string
  email: string
  role: UserRole
  departments: DeptRef[]
  employeeTypeId: string | null
  employeeTypeName: string | null
  isActive: boolean
  createdAt: string
}

export interface Department {
  id: string
  name: string
  approvalCycle: ApprovalCycle
  entryMethod: EntryMethod
}

export const tenantUsersApi = {
  listUsers: (tenantId: string) =>
    get<UserDto[]>(`/tenants/${tenantId}/users`),

  createUser: (tenantId: string, body: {
    fullName: string; email: string; password: string
    role: UserRole; departmentIds: string[]; employeeTypeId?: string
  }) => post<UserDto>(`/tenants/${tenantId}/users`, body),

  updateUser: (tenantId: string, userId: string, body: {
    fullName: string; email: string; role: UserRole
    departmentIds: string[]; isActive: boolean; employeeTypeId?: string
  }) => put<UserDto>(`/tenants/${tenantId}/users/${userId}`, body),

  resetPassword: (tenantId: string, userId: string, newPassword: string) =>
    post<void>(`/tenants/${tenantId}/users/${userId}/reset-password`, { newPassword }),

  toggleUserActive: (tenantId: string, userId: string) =>
    post<{ id: string; isActive: boolean }>(`/tenants/${tenantId}/users/${userId}/toggle-active`),

  deleteUser: (tenantId: string, userId: string) =>
    del(`/tenants/${tenantId}/users/${userId}`),

  listDepartments: (tenantId: string) =>
    get<Department[]>(`/tenants/${tenantId}/departments`),

  createDepartment: (tenantId: string, body: {
    name: string; approvalCycle: ApprovalCycle; entryMethod: EntryMethod
  }) => post<Department>(`/tenants/${tenantId}/departments`, body),
}
