import { del, get, post, put } from './client'

export interface EmployeeTypeDto {
  id: string
  name: string
  description: string | null
  isActive: boolean
  createdAt: string
}

export const employeeTypesApi = {
  list:   ()                              => get<EmployeeTypeDto[]>('/employee-types'),

  create: (body: { name: string; description?: string }) =>
    post<EmployeeTypeDto>('/employee-types', body),

  update: (id: string, body: { name: string; description?: string; isActive: boolean }) =>
    put<EmployeeTypeDto>(`/employee-types/${id}`, body),

  delete: (id: string) => del(`/employee-types/${id}`),
}
