import { FormEvent, useEffect, useState } from 'react'
import { casesApi, periodsApi, timeEntriesApi, type Case, type Period, type TimeEntry } from '../api/timeEntries'
import styles from './TimeEntry.module.css'

function todayStr() {
  return new Date().toISOString().slice(0, 10)
}

export default function TimeEntry() {
  const [cases, setCases] = useState<Case[]>([])
  const [entries, setEntries] = useState<TimeEntry[]>([])
  const [period, setPeriod] = useState<Period | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)

  // form state
  const [caseId, setCaseId] = useState('')
  const [date, setDate] = useState(todayStr())
  const [hours, setHours] = useState('')
  const [note, setNote] = useState('')
  const [saving, setSaving] = useState(false)
  const [formError, setFormError] = useState<string | null>(null)

  useEffect(() => {
    Promise.all([casesApi.list(), periodsApi.listMine()])
      .then(([c, periods]) => {
        setCases(c.filter(x => x.status === 'Active'))
        // show the most recent open/submitted period, or null
        const current = periods.find(p => p.status === 'Open' || p.status === 'Rejected')
          ?? periods[0] ?? null
        setPeriod(current)
        if (current) return timeEntriesApi.list(current.id)
        return []
      })
      .then(setEntries)
      .catch(err => setError(err.message))
      .finally(() => setLoading(false))
  }, [])

  async function handleAdd(e: FormEvent) {
    e.preventDefault()
    setFormError(null)
    setSaving(true)
    try {
      const entry = await timeEntriesApi.create({
        caseId,
        date,
        hours: parseFloat(hours),
        note: note || undefined,
      })
      setEntries(prev => [...prev, entry])
      // refresh period (it may have been auto-created)
      if (!period) {
        const periods = await periodsApi.listMine()
        setPeriod(periods.find(p => p.status === 'Open' || p.status === 'Rejected') ?? null)
      }
      setHours('')
      setNote('')
    } catch (err: any) {
      setFormError(err.message)
    } finally {
      setSaving(false)
    }
  }

  async function handleDelete(id: string) {
    await timeEntriesApi.delete(id).catch(err => setError(err.message))
    setEntries(prev => prev.filter(e => e.id !== id))
  }

  async function handleSubmit() {
    if (!period) return
    try {
      const updated = await periodsApi.submit(period.id)
      setPeriod(updated)
    } catch (err: any) {
      setError(err.message)
    }
  }

  const totalHours = entries.reduce((s, e) => s + e.hours, 0)
  const canEdit = !period || period.status === 'Open'
  const canSubmit = period?.status === 'Open' && entries.length > 0

  if (loading) return <p className={styles.status}>Henter data…</p>
  if (error) return <p className={styles.status + ' ' + styles.err}>{error}</p>

  return (
    <div className={styles.page}>
      <div className={styles.header}>
        <div>
          <h1 className={styles.title}>Tidsregistrering</h1>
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

      {canEdit && (
        <form onSubmit={handleAdd} className={styles.form}>
          <select
            className={styles.select}
            value={caseId}
            onChange={e => setCaseId(e.target.value)}
            required
          >
            <option value="">Vælg sag…</option>
            {cases.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
          </select>

          <input
            type="date"
            className={styles.input}
            value={date}
            onChange={e => setDate(e.target.value)}
            required
          />

          <input
            type="number"
            className={styles.input}
            placeholder="Timer (f.eks. 7.5)"
            step="0.25"
            min="0.25"
            max="24"
            value={hours}
            onChange={e => setHours(e.target.value)}
            required
          />

          <input
            type="text"
            className={styles.input}
            placeholder="Note (valgfri)"
            value={note}
            onChange={e => setNote(e.target.value)}
          />

          <button type="submit" className={styles.addBtn} disabled={saving}>
            {saving ? '…' : '+ Tilføj'}
          </button>

          {formError && <p className={styles.err}>{formError}</p>}
        </form>
      )}

      <table className={styles.table}>
        <thead>
          <tr>
            <th>Dato</th>
            <th>Sag</th>
            <th>Timer</th>
            <th>Note</th>
            {canEdit && <th></th>}
          </tr>
        </thead>
        <tbody>
          {entries.length === 0 && (
            <tr><td colSpan={5} className={styles.empty}>Ingen registreringer endnu</td></tr>
          )}
          {entries.map(e => (
            <tr key={e.id}>
              <td>{e.date}</td>
              <td>{e.caseName}</td>
              <td>{e.hours}</td>
              <td>{e.note ?? '—'}</td>
              {canEdit && (
                <td>
                  <button className={styles.deleteBtn} onClick={() => handleDelete(e.id)}>
                    Slet
                  </button>
                </td>
              )}
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr>
            <td colSpan={2}><strong>Total</strong></td>
            <td><strong>{totalHours.toFixed(2)}</strong></td>
            <td colSpan={canEdit ? 2 : 1} />
          </tr>
        </tfoot>
      </table>
    </div>
  )
}

function StatusBadge({ status }: { status: Period['status'] }) {
  const map = {
    Open: { label: 'Åben', cls: styles.badgeOpen },
    Submitted: { label: 'Indsendt', cls: styles.badgeSubmitted },
    Approved: { label: 'Godkendt', cls: styles.badgeApproved },
    Rejected: { label: 'Afvist', cls: styles.badgeRejected },
  }
  const { label, cls } = map[status]
  return <span className={`${styles.badge} ${cls}`}>{label}</span>
}
