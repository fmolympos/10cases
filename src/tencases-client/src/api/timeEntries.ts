import { del, get, post, put } from './client'

export interface TimeEntry {
  id: string
  caseId: string
  caseName: string
  approvalPeriodId: string
  date: string
  hours: number
  salaryPartId: string | null
  salaryPartName: string | null
  costPrice: number
  salesPrice: number
  note: string | null
  createdAt: string
  updatedAt: string
}

export interface Period {
  id: string
  userId: string
  employeeName: string
  departmentId: string
  periodStart: string
  periodEnd: string
  status: 'Open' | 'Submitted' | 'Approved' | 'Rejected'
  approvedByUserId: string | null
  approvedAt: string | null
  rejectionNote: string | null
}

export interface PeriodDetail extends Period {
  entries: TimeEntry[]
}

export interface Case {
  id: string
  caseNo: string
  name: string
  description: string | null
  startDate: string | null
  endDate: string | null
  status: 'NotStarted' | 'Active' | 'Paused' | 'Archived'
  departments: { id: string; name: string }[]
}

export const timeEntriesApi = {
  list: (params?: { periodId?: string; startDate?: string; endDate?: string }) => {
    const qs = new URLSearchParams()
    if (params?.periodId)  qs.set('periodId',  params.periodId)
    if (params?.startDate) qs.set('startDate', params.startDate)
    if (params?.endDate)   qs.set('endDate',   params.endDate)
    return get<TimeEntry[]>(`/time-entries${qs.size ? `?${qs}` : ''}`)
  },

  create: (body: {
    caseId: string; date: string; hours: number;
    note?: string; departmentId?: string; salaryPartId?: string
  }) => post<TimeEntry>('/time-entries', body),

  update: (id: string, body: { caseId?: string; hours?: number; note?: string }) =>
    put<TimeEntry>(`/time-entries/${id}`, body),

  delete: (id: string) => del(`/time-entries/${id}`),
}

export const periodsApi = {
  listMine: (year?: number, month?: number) => {
    const params = new URLSearchParams()
    if (year) params.set('year', String(year))
    if (month) params.set('month', String(month))
    const qs = params.size ? `?${params}` : ''
    return get<Period[]>(`/periods${qs}`)
  },

  listTeam: (params?: { year?: number; month?: number; status?: string }) => {
    const qs = new URLSearchParams()
    if (params?.year) qs.set('year', String(params.year))
    if (params?.month) qs.set('month', String(params.month))
    if (params?.status) qs.set('status', params.status)
    return get<Period[]>(`/periods/team${qs.size ? `?${qs}` : ''}`)
  },

  get: (id: string) => get<PeriodDetail>(`/periods/${id}`),

  submit: (id: string) => post<Period>(`/periods/${id}/submit`),
  approve: (id: string) => post<Period>(`/periods/${id}/approve`),
  reject: (id: string, note: string) => post<Period>(`/periods/${id}/reject`, { note }),
}

export const casesApi = {
  list: () => get<Case[]>('/cases'),
}
