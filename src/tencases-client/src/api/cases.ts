import { del, get, post, put } from './client'

export type CaseStatus = 'NotStarted' | 'Active' | 'Paused' | 'Archived'

export interface DeptRef { id: string; name: string }

export interface CaseDto {
  id: string
  caseNo: string
  name: string
  description: string | null
  startDate: string | null
  endDate: string | null
  status: CaseStatus
  departments: DeptRef[]
}

export const STATUS_LABELS: Record<CaseStatus, string> = {
  NotStarted: 'Not started',
  Active:     'Active',
  Paused:     'Paused',
  Archived:   'Archived',
}

export const casesApi = {
  list: (params?: { departmentId?: string; status?: CaseStatus }) => {
    const qs = new URLSearchParams()
    if (params?.departmentId) qs.set('departmentId', params.departmentId)
    if (params?.status)       qs.set('status', params.status)
    return get<CaseDto[]>(`/cases${qs.size ? `?${qs}` : ''}`)
  },
  get:    (id: string)          => get<CaseDto>(`/cases/${id}`),
  create: (body: {
    caseNo: string; name: string; description?: string | null
    startDate?: string | null; endDate?: string | null
    departmentIds: string[]
  }) => post<CaseDto>('/cases', body),
  update: (id: string, body: {
    caseNo: string; name: string; description?: string | null
    startDate?: string | null; endDate?: string | null
    status: CaseStatus; departmentIds: string[]
  }) => put<CaseDto>(`/cases/${id}`, body),
  delete: (id: string) => del(`/cases/${id}`),
}
