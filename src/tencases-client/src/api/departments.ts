import { get } from './client'

export type ApprovalCycle = 'Weekly' | 'Monthly'
export type EntryMethod   = 'Daily'  | 'WeeklyTimesheet'

export interface Department {
  id: string
  name: string
  approvalCycle: ApprovalCycle
  entryMethod: EntryMethod
}

export const departmentsApi = {
  list: () => get<Department[]>('/departments'),
}
