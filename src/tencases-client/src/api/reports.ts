import { get } from './client'

export interface HoursByEmployeeRow {
  userId: string
  fullName: string
  email: string
  departmentId: string
  departmentName: string
  periodStart: string
  periodEnd: string
  periodStatus: 'Open' | 'Submitted' | 'Approved' | 'Rejected'
  totalHours: number
}

export interface HoursByCaseRow {
  caseId: string
  caseName: string
  periodStart: string
  periodEnd: string
  entryCount: number
  totalHours: number
}

export interface ApprovalStatusRow {
  userId: string
  fullName: string
  email: string
  departmentId: string
  departmentName: string
  periodStart: string
  periodEnd: string
  status: 'Open' | 'Submitted' | 'Approved' | 'Rejected'
  totalHours: number
  approvedAt: string | null
}

export type ReportFormat = 'json' | 'csv' | 'xlsx'

function buildQs(params: Record<string, string | number | undefined | null>): string {
  const qs = new URLSearchParams()
  for (const [k, v] of Object.entries(params))
    if (v !== undefined && v !== null && v !== '') qs.set(k, String(v))
  return qs.size ? `?${qs}` : ''
}

export const reportsApi = {
  hoursByEmployee: (p: {
    year?: number; month?: number; departmentId?: string; userId?: string
  }) => get<HoursByEmployeeRow[]>(`/reports/hours-by-employee${buildQs(p)}`),

  hoursByCase: (p: {
    year?: number; month?: number; departmentId?: string; caseId?: string
  }) => get<HoursByCaseRow[]>(`/reports/hours-by-case${buildQs(p)}`),

  approvalStatus: (p: {
    year?: number; month?: number; departmentId?: string; userId?: string
  }) => get<ApprovalStatusRow[]>(`/reports/approval-status${buildQs(p)}`),

  // Download triggers a browser file save
  downloadUrl: (
    endpoint: 'hours-by-employee' | 'hours-by-case' | 'approval-status',
    format: 'csv' | 'xlsx',
    params: Record<string, string | number | undefined | null>
  ) => `/api/reports/${endpoint}${buildQs({ ...params, format })}`,
}
