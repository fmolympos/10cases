import { useEffect, useRef, useState } from 'react'
import { periodsApi, timeEntriesApi, type Case, type Period, type TimeEntry } from '../api/timeEntries'
import { casesApi } from '../api/cases'
import { salaryPartsApi, type UserSalaryPartDto } from '../api/salaryParts'
import { useAuth } from '../context/AuthContext'
import styles from './WeeklyTimesheet.module.css'

// ── Week helpers ──────────────────────────────────────────────────────────────

function getMondayOf(d: Date): Date {
  const day = d.getDay()           // 0 = Sun … 6 = Sat
  const diff = day === 0 ? -6 : 1 - day
  const monday = new Date(d)
  monday.setDate(d.getDate() + diff)
  monday.setHours(0, 0, 0, 0)
  return monday
}

function addDays(d: Date, n: number): Date {
  const r = new Date(d)
  r.setDate(d.getDate() + n)
  return r
}

function toDateStr(d: Date): string {
  return d.toISOString().slice(0, 10)
}

function isoWeekNumber(d: Date): number {
  const jan4 = new Date(d.getFullYear(), 0, 4)
  const startOfWeek1 = getMondayOf(jan4)
  const diffMs = getMondayOf(d).getTime() - startOfWeek1.getTime()
  return Math.round(diffMs / (7 * 86400000)) + 1
}

function fmtShortDate(d: Date): string {
  return `${String(d.getDate()).padStart(2, '0')}-${String(d.getMonth() + 1).padStart(2, '0')}`
}

const DAY_NAMES = ['Man', 'Tir', 'Ons', 'Tor', 'Fre', 'Lør', 'Søn']

// ── Types ─────────────────────────────────────────────────────────────────────

interface CellState {
  entryId?: string
  hours: number        // current committed value (matches DB)
  draft: string        // what's in the input right now
  saving: boolean
}

// caseId → dateStr → cell
type GridState = Record<string, Record<string, CellState>>

// ── Component ─────────────────────────────────────────────────────────────────

export default function WeeklyTimesheet({ departmentId }: { departmentId?: string } = {}) {
  const { user } = useAuth()
  const restrictFuture = user?.appRole === 'Employee' || user?.appRole === 'Manager'
  const todayStr = toDateStr(new Date())
  const [weekStart,      setWeekStart]      = useState(() => getMondayOf(new Date()))
  const [cases,          setCases]          = useState<Case[]>([])
  const [grid,           setGrid]           = useState<GridState>({})
  const [caseOrder,      setCaseOrder]      = useState<string[]>([])
  const [period,         setPeriod]         = useState<Period | null>(null)
  const [loading,        setLoading]        = useState(true)
  const [error,          setError]          = useState<string | null>(null)
  const [addCaseId,      setAddCaseId]      = useState('')
  const [mySalaryParts,  setMySalaryParts]  = useState<UserSalaryPartDto[]>([])
  const [salaryPartId,   setSalaryPartId]   = useState<string>('')

  const weekDays = Array.from({ length: 7 }, (_, i) => addDays(weekStart, i))
  const weekEnd  = weekDays[6]

  // ── Load data when week changes ───────────────────────────────────────────

  useEffect(() => {
    setLoading(true)
    setError(null)

    const startStr = toDateStr(weekStart)
    const endStr   = toDateStr(weekEnd)

    Promise.all([
      casesApi.list({ status: 'Active', departmentId }),
      timeEntriesApi.list({ startDate: startStr, endDate: endStr }),
      periodsApi.listMine(),
      salaryPartsApi.getMy(),
    ])
      .then(([allCases, entries, periods, myParts]) => {
        setCases(allCases.filter(c => c.status === 'Active'))
        setMySalaryParts(myParts)
        if (myParts.length === 1 && !salaryPartId)
          setSalaryPartId(myParts[0].salaryPartId)

        // Build grid from entries
        const newGrid: GridState = {}
        const newOrder: string[] = []

        for (const e of entries) {
          if (!newGrid[e.caseId]) {
            newGrid[e.caseId] = {}
            newOrder.push(e.caseId)
          }
          newGrid[e.caseId][e.date] = {
            entryId: e.id,
            hours: e.hours,
            draft: e.hours > 0 ? String(e.hours) : '',
            saving: false,
          }
        }

        setGrid(newGrid)
        setCaseOrder(newOrder)

        // Find the period that covers this week
        const matchingPeriod = periods.find(
          p => p.periodStart <= endStr && p.periodEnd >= startStr &&
               (p.status === 'Open' || p.status === 'Submitted' || p.status === 'Rejected')
        ) ?? null
        setPeriod(matchingPeriod)
      })
      .catch(err => setError(err.message))
      .finally(() => setLoading(false))
  }, [weekStart])

  // ── Cell helpers ──────────────────────────────────────────────────────────

  function getCell(caseId: string, dateStr: string): CellState {
    return grid[caseId]?.[dateStr] ?? { hours: 0, draft: '', saving: false }
  }

  function setCell(caseId: string, dateStr: string, patch: Partial<CellState>) {
    setGrid(prev => ({
      ...prev,
      [caseId]: {
        ...(prev[caseId] ?? {}),
        [dateStr]: { ...getCell(caseId, dateStr), ...patch },
      },
    }))
  }

  // ── Save a cell on blur ───────────────────────────────────────────────────

  async function handleBlur(caseId: string, dateStr: string) {
    if (period?.status === 'Submitted') return   // locked from editing

    const cell  = getCell(caseId, dateStr)
    const hours = parseFloat(cell.draft)
    const valid = !isNaN(hours) && hours >= 0

    if (!valid) {
      // Revert draft to last committed value
      setCell(caseId, dateStr, { draft: cell.hours > 0 ? String(cell.hours) : '' })
      return
    }

    if (hours === cell.hours) return  // no change

    setCell(caseId, dateStr, { saving: true })

    try {
      if (hours === 0 && cell.entryId) {
        // Delete
        await timeEntriesApi.delete(cell.entryId)
        setCell(caseId, dateStr, { entryId: undefined, hours: 0, draft: '', saving: false })
      } else if (hours > 0 && cell.entryId) {
        // Update
        await timeEntriesApi.update(cell.entryId, { hours })
        setCell(caseId, dateStr, { hours, draft: String(hours), saving: false })
      } else if (hours > 0) {
        // Create
        const entry = await timeEntriesApi.create({
          caseId, date: dateStr, hours,
          salaryPartId: salaryPartId || undefined,
        })
        setCell(caseId, dateStr, {
          entryId: entry.id, hours, draft: String(hours), saving: false,
        })
        // Refresh period (auto-created on first entry)
        const periods = await periodsApi.listMine()
        const startStr = toDateStr(weekStart)
        const endStr   = toDateStr(weekEnd)
        const p = periods.find(
          p => p.periodStart <= endStr && p.periodEnd >= startStr &&
               (p.status === 'Open' || p.status === 'Submitted' || p.status === 'Rejected')
        ) ?? null
        setPeriod(p)
      } else {
        setCell(caseId, dateStr, { saving: false, draft: '' })
      }
    } catch (err: any) {
      setError(err.message)
      setCell(caseId, dateStr, { saving: false, draft: cell.hours > 0 ? String(cell.hours) : '' })
    }
  }

  // ── Add case row ──────────────────────────────────────────────────────────

  function handleAddCase() {
    if (!addCaseId || caseOrder.includes(addCaseId)) return
    setCaseOrder(prev => [...prev, addCaseId])
    setAddCaseId('')
  }

  // ── Submit period ─────────────────────────────────────────────────────────

  async function handleSubmit() {
    if (!period) return
    try {
      const updated = await periodsApi.submit(period.id)
      setPeriod(updated)
    } catch (err: any) {
      setError(err.message)
    }
  }

  // ── Computed totals ───────────────────────────────────────────────────────

  const rowTotals: Record<string, number> = {}
  const colTotals: Record<string, number> = {}
  let grandTotal = 0

  for (const caseId of caseOrder) {
    rowTotals[caseId] = 0
    for (const day of weekDays) {
      const dateStr = toDateStr(day)
      const h = getCell(caseId, dateStr).hours
      rowTotals[caseId] += h
      colTotals[dateStr] = (colTotals[dateStr] ?? 0) + h
      grandTotal += h
    }
  }

  const canEdit  = !period || period.status === 'Open' || period.status === 'Rejected'
  const isFuture = (dateStr: string) => restrictFuture && dateStr > todayStr
  const canSubmit = period?.status === 'Open' && grandTotal > 0
  const weekNum  = isoWeekNumber(weekStart)

  if (loading) return <p className={styles.status}>Henter data…</p>

  return (
    <div className={styles.page}>

      {/* ── Header ── */}
      <div className={styles.header}>
        <div>
          <h1 className={styles.title}>Ugeskema</h1>
          {period && (
            <p className={styles.periodLabel}>
              Periode: {period.periodStart} – {period.periodEnd}
              <StatusBadge status={period.status} />
            </p>
          )}
          {period?.rejectionNote && (
            <p className={styles.rejectionNote}>Afvist: {period.rejectionNote}</p>
          )}
        </div>
        {canSubmit && (
          <button className={styles.submitBtn} onClick={handleSubmit}>
            Indsend til godkendelse
          </button>
        )}
      </div>

      {error && <p className={styles.error}>{error}</p>}

      {/* ── Salary part selector (only when user has multiple) ── */}
      {mySalaryParts.length > 1 && (
        <div className={styles.salaryPartRow}>
          <label className={styles.salaryPartLabel}>Salary part for new entries:</label>
          <select
            className={styles.salaryPartSelect}
            value={salaryPartId}
            onChange={e => setSalaryPartId(e.target.value)}
          >
            <option value="">— None —</option>
            {mySalaryParts.map(p => (
              <option key={p.salaryPartId} value={p.salaryPartId}>
                {p.name} (cost: {p.costPrice.toFixed(2)} / sales: {p.salesPrice.toFixed(2)})
              </option>
            ))}
          </select>
        </div>
      )}

      {/* ── Week navigation ── */}
      <div className={styles.weekNav}>
        <button className={styles.navBtn} onClick={() => setWeekStart(d => addDays(d, -7))}>
          ‹
        </button>
        <span className={styles.weekLabel}>
          Uge {weekNum} &nbsp;
          <span className={styles.weekRange}>
            ({fmtShortDate(weekStart)} → {fmtShortDate(weekEnd)} {weekEnd.getFullYear()})
          </span>
        </span>
        <button className={styles.navBtn} onClick={() => setWeekStart(d => addDays(d, 7))}>
          ›
        </button>
        <button
          className={styles.todayBtn}
          onClick={() => setWeekStart(getMondayOf(new Date()))}
        >
          I dag
        </button>
      </div>

      {/* ── Grid ── */}
      <div className={styles.tableWrap}>
        <table className={styles.table}>
          <thead>
            <tr>
              <th className={styles.caseCol}>Projekt / Opgave</th>
              {weekDays.map((d, i) => (
                <th key={i} className={isWeekend(d) ? styles.weekend : ''}>
                  <div>{DAY_NAMES[i]}</div>
                  <div className={styles.dateNum}>{fmtShortDate(d)}</div>
                </th>
              ))}
              <th className={styles.totalCol}>Total</th>
            </tr>
          </thead>

          <tbody>
            {caseOrder.length === 0 && (
              <tr>
                <td colSpan={9} className={styles.empty}>
                  Ingen registreringer. Tilføj en sag nedenfor for at starte.
                </td>
              </tr>
            )}

            {caseOrder.map(caseId => {
              const found = cases.find(c => c.id === caseId)
              const caseName = found ? `${found.caseNo} — ${found.name}` : caseId
              return (
                <tr key={caseId}>
                  <td className={styles.caseName}>{caseName}</td>
                  {weekDays.map(day => {
                    const dateStr = toDateStr(day)
                    const cell    = getCell(caseId, dateStr)
                    return (
                      <td key={dateStr} className={[
                        isWeekend(day) ? styles.weekend : '',
                        isFuture(dateStr) ? styles.futureCell : '',
                      ].join(' ')}>
                        {canEdit && !isFuture(dateStr) ? (
                          <input
                            type="number"
                            className={`${styles.cellInput} ${cell.saving ? styles.saving : ''}`}
                            value={cell.draft}
                            min="0"
                            max="24"
                            step="0.25"
                            onChange={e => setCell(caseId, dateStr, { draft: e.target.value })}
                            onBlur={() => handleBlur(caseId, dateStr)}
                          />
                        ) : (
                          <span className={styles.cellReadonly}>
                            {cell.hours > 0 ? cell.hours : ''}
                          </span>
                        )}
                      </td>
                    )
                  })}
                  <td className={styles.rowTotal}>
                    {rowTotals[caseId] > 0 ? rowTotals[caseId].toFixed(2) : '—'}
                  </td>
                </tr>
              )
            })}
          </tbody>

          <tfoot>
            <tr className={styles.totalRow}>
              <td><strong>TOTAL</strong></td>
              {weekDays.map(day => {
                const dateStr = toDateStr(day)
                const t = colTotals[dateStr] ?? 0
                return (
                  <td key={dateStr} className={isWeekend(day) ? styles.weekend : ''}>
                    <strong>{t > 0 ? t.toFixed(2) : '—'}</strong>
                  </td>
                )
              })}
              <td><strong>{grandTotal > 0 ? grandTotal.toFixed(2) : '—'}</strong></td>
            </tr>
          </tfoot>
        </table>
      </div>

      {/* ── Add case row ── */}
      {canEdit && (
        <div className={styles.addRow}>
          <select
            className={styles.addSelect}
            value={addCaseId}
            onChange={e => setAddCaseId(e.target.value)}
          >
            <option value="">+ Tilføj sag til skema…</option>
            {cases
              .filter(c => !caseOrder.includes(c.id))
              .map(c => <option key={c.id} value={c.id}>{c.caseNo} — {c.name}</option>)}
          </select>
          <button
            className={styles.addBtn}
            disabled={!addCaseId}
            onClick={handleAddCase}
          >
            Tilføj
          </button>
        </div>
      )}
    </div>
  )
}

function isWeekend(d: Date): boolean {
  return d.getDay() === 0 || d.getDay() === 6
}

function StatusBadge({ status }: { status: Period['status'] }) {
  const map = {
    Open:      { label: 'Åben',     cls: styles.badgeOpen },
    Submitted: { label: 'Indsendt', cls: styles.badgeSubmitted },
    Approved:  { label: 'Godkendt', cls: styles.badgeApproved },
    Rejected:  { label: 'Afvist',   cls: styles.badgeRejected },
  }
  const { label, cls } = map[status]
  return <span className={`${styles.badge} ${cls}`}>{label}</span>
}
