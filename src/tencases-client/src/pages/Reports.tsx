import { useEffect, useState } from 'react'
import { reportsApi, type ApprovalStatusRow, type HoursByCaseRow, type HoursByEmployeeRow } from '../api/reports'
import styles from './Reports.module.css'

type Tab = 'employee' | 'case' | 'approval'

const CURRENT_YEAR  = new Date().getFullYear()
const CURRENT_MONTH = new Date().getMonth() + 1

export default function Reports() {
  const [tab, setTab]         = useState<Tab>('employee')
  const [year, setYear]       = useState<number>(CURRENT_YEAR)
  const [month, setMonth]     = useState<number>(CURRENT_MONTH)

  // data state per tab
  const [empRows,      setEmpRows]      = useState<HoursByEmployeeRow[]>([])
  const [caseRows,     setCaseRows]     = useState<HoursByCaseRow[]>([])
  const [statusRows,   setStatusRows]   = useState<ApprovalStatusRow[]>([])
  const [loading,  setLoading]  = useState(false)
  const [error,    setError]    = useState<string | null>(null)

  useEffect(() => { fetchData() }, [tab, year, month])

  async function fetchData() {
    setLoading(true)
    setError(null)
    const params = { year, month }
    try {
      if (tab === 'employee') setEmpRows(await reportsApi.hoursByEmployee(params))
      if (tab === 'case')     setCaseRows(await reportsApi.hoursByCase(params))
      if (tab === 'approval') setStatusRows(await reportsApi.approvalStatus(params))
    } catch (e: any) {
      setError(e.message)
    } finally {
      setLoading(false)
    }
  }

  function download(format: 'csv' | 'xlsx') {
    const endpoint =
      tab === 'employee' ? 'hours-by-employee' :
      tab === 'case'     ? 'hours-by-case'     : 'approval-status'

    const token = localStorage.getItem('accessToken') ?? ''
    const url = reportsApi.downloadUrl(endpoint, format, { year, month })

    // Fetch with auth header, then trigger browser download
    fetch(url, { headers: { Authorization: `Bearer ${token}` } })
      .then(r => r.blob())
      .then(blob => {
        const a = document.createElement('a')
        a.href = URL.createObjectURL(blob)
        a.download = `${endpoint}-${year}-${String(month).padStart(2, '0')}.${format}`
        a.click()
        URL.revokeObjectURL(a.href)
      })
      .catch(e => setError(e.message))
  }

  const months = [
    'Januar','Februar','Marts','April','Maj','Juni',
    'Juli','August','September','Oktober','November','December'
  ]

  return (
    <div className={styles.page}>
      <div className={styles.topBar}>
        <h1 className={styles.title}>Rapporter</h1>

        <div className={styles.controls}>
          <select className={styles.select} value={year} onChange={e => setYear(+e.target.value)}>
            {[CURRENT_YEAR - 1, CURRENT_YEAR, CURRENT_YEAR + 1].map(y => (
              <option key={y} value={y}>{y}</option>
            ))}
          </select>

          <select className={styles.select} value={month} onChange={e => setMonth(+e.target.value)}>
            {months.map((m, i) => <option key={i + 1} value={i + 1}>{m}</option>)}
          </select>

          <button className={styles.exportBtn} onClick={() => download('csv')}>
            ↓ CSV
          </button>
          <button className={styles.exportBtn} onClick={() => download('xlsx')}>
            ↓ Excel
          </button>
        </div>
      </div>

      <div className={styles.tabs}>
        {(['employee', 'case', 'approval'] as Tab[]).map(t => (
          <button
            key={t}
            className={`${styles.tab} ${tab === t ? styles.tabActive : ''}`}
            onClick={() => setTab(t)}
          >
            {t === 'employee' ? 'Timer pr. medarbejder' :
             t === 'case'     ? 'Timer pr. sag'         : 'Godkendelsesstatus'}
          </button>
        ))}
      </div>

      {error   && <p className={styles.error}>{error}</p>}
      {loading && <p className={styles.status}>Henter…</p>}

      {!loading && !error && (
        <>
          {tab === 'employee' && <EmployeeTable rows={empRows} />}
          {tab === 'case'     && <CaseTable     rows={caseRows} />}
          {tab === 'approval' && <ApprovalTable rows={statusRows} />}
        </>
      )}
    </div>
  )
}

// ── Sub-tables ────────────────────────────────────────────────────────────────

function EmployeeTable({ rows }: { rows: HoursByEmployeeRow[] }) {
  const total = rows.reduce((s, r) => s + r.totalHours, 0)
  return (
    <Table
      headers={['Medarbejder', 'Email', 'Afdeling', 'Periode', 'Status', 'Timer']}
      empty={rows.length === 0}
    >
      {rows.map(r => (
        <tr key={r.userId + r.periodStart}>
          <td>{r.fullName}</td>
          <td className={styles.muted}>{r.email}</td>
          <td>{r.departmentName}</td>
          <td className={styles.mono}>{r.periodStart} – {r.periodEnd}</td>
          <td><StatusBadge status={r.periodStatus} /></td>
          <td className={styles.num}>{r.totalHours.toFixed(2)}</td>
        </tr>
      ))}
      <TotalRow cols={6} total={total} />
    </Table>
  )
}

function CaseTable({ rows }: { rows: HoursByCaseRow[] }) {
  const total = rows.reduce((s, r) => s + r.totalHours, 0)
  return (
    <Table
      headers={['Sag', 'Periode', 'Antal poster', 'Timer']}
      empty={rows.length === 0}
    >
      {rows.map(r => (
        <tr key={r.caseId + r.periodStart}>
          <td>{r.caseName}</td>
          <td className={styles.mono}>{r.periodStart} – {r.periodEnd}</td>
          <td className={styles.num}>{r.entryCount}</td>
          <td className={styles.num}>{r.totalHours.toFixed(2)}</td>
        </tr>
      ))}
      <TotalRow cols={4} total={total} />
    </Table>
  )
}

function ApprovalTable({ rows }: { rows: ApprovalStatusRow[] }) {
  return (
    <Table
      headers={['Medarbejder', 'Afdeling', 'Periode', 'Status', 'Timer', 'Godkendt']}
      empty={rows.length === 0}
    >
      {rows.map(r => (
        <tr key={r.userId + r.periodStart}>
          <td>
            <div>{r.fullName}</div>
            <div className={styles.muted}>{r.email}</div>
          </td>
          <td>{r.departmentName}</td>
          <td className={styles.mono}>{r.periodStart} – {r.periodEnd}</td>
          <td><StatusBadge status={r.status} /></td>
          <td className={styles.num}>{r.totalHours.toFixed(2)}</td>
          <td className={styles.muted}>{r.approvedAt ? fmtDate(r.approvedAt) : '—'}</td>
        </tr>
      ))}
    </Table>
  )
}

// ── Shared components ─────────────────────────────────────────────────────────

function Table({ headers, children, empty }: {
  headers: string[]
  children: React.ReactNode
  empty: boolean
}) {
  return (
    <div className={styles.tableWrap}>
      <table className={styles.table}>
        <thead>
          <tr>{headers.map(h => <th key={h}>{h}</th>)}</tr>
        </thead>
        <tbody>
          {empty
            ? <tr><td colSpan={headers.length} className={styles.empty}>Ingen data for denne periode</td></tr>
            : children}
        </tbody>
      </table>
    </div>
  )
}

function TotalRow({ cols, total }: { cols: number; total: number }) {
  return (
    <tr className={styles.totalRow}>
      <td colSpan={cols - 1}><strong>Total</strong></td>
      <td className={styles.num}><strong>{total.toFixed(2)}</strong></td>
    </tr>
  )
}

type Status = 'Open' | 'Submitted' | 'Approved' | 'Rejected'
function StatusBadge({ status }: { status: Status }) {
  const map: Record<Status, { label: string; cls: string }> = {
    Open:      { label: 'Åben',     cls: styles.badgeOpen },
    Submitted: { label: 'Indsendt', cls: styles.badgeSubmitted },
    Approved:  { label: 'Godkendt', cls: styles.badgeApproved },
    Rejected:  { label: 'Afvist',   cls: styles.badgeRejected },
  }
  const { label, cls } = map[status]
  return <span className={`${styles.badge} ${cls}`}>{label}</span>
}

function fmtDate(iso: string) {
  return new Date(iso).toLocaleDateString('da-DK', { day: '2-digit', month: '2-digit', year: 'numeric' })
}
