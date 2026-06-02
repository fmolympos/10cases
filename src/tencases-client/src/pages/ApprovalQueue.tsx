import { useEffect, useState } from 'react'
import { periodsApi, type Period, type PeriodDetail } from '../api/timeEntries'
import styles from './ApprovalQueue.module.css'

export default function ApprovalQueue() {
  const [periods, setPeriods] = useState<Period[]>([])
  const [selected, setSelected] = useState<PeriodDetail | null>(null)
  const [loading, setLoading] = useState(true)
  const [actionLoading, setActionLoading] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [rejectNote, setRejectNote] = useState('')
  const [showRejectForm, setShowRejectForm] = useState(false)
  const [statusFilter, setStatusFilter] = useState<string>('Submitted')

  useEffect(() => {
    load()
  }, [statusFilter])

  async function load() {
    setLoading(true)
    try {
      const data = await periodsApi.listTeam({ status: statusFilter || undefined })
      setPeriods(data)
      setSelected(null)
    } catch (err: any) {
      setError(err.message)
    } finally {
      setLoading(false)
    }
  }

  async function selectPeriod(p: Period) {
    try {
      const detail = await periodsApi.get(p.id)
      setSelected(detail)
      setShowRejectForm(false)
      setRejectNote('')
    } catch (err: any) {
      setError(err.message)
    }
  }

  async function handleApprove() {
    if (!selected) return
    setActionLoading(true)
    try {
      await periodsApi.approve(selected.id)
      await load()
    } catch (err: any) {
      setError(err.message)
    } finally {
      setActionLoading(false)
    }
  }

  async function handleReject() {
    if (!selected || !rejectNote.trim()) return
    setActionLoading(true)
    try {
      await periodsApi.reject(selected.id, rejectNote.trim())
      await load()
    } catch (err: any) {
      setError(err.message)
    } finally {
      setActionLoading(false)
      setShowRejectForm(false)
      setRejectNote('')
    }
  }

  return (
    <div className={styles.page}>
      <div className={styles.pageHeader}>
        <h1 className={styles.title}>Godkendelseskø</h1>
        <select
          className={styles.filterSelect}
          value={statusFilter}
          onChange={e => setStatusFilter(e.target.value)}
        >
          <option value="Submitted">Afventer godkendelse</option>
          <option value="Approved">Godkendte</option>
          <option value="Open">Åbne</option>
          <option value="">Alle</option>
        </select>
      </div>

      {error && <p className={`${styles.status} ${styles.err}`}>{error}</p>}

      {loading
        ? <p className={styles.status}>Henter…</p>
        : (
          <div className={styles.layout}>
            <ul className={styles.list}>
              {periods.length === 0 && (
                <li className={styles.emptyList}>Ingen perioder</li>
              )}
              {periods.map(p => (
                <li
                  key={p.id}
                  className={`${styles.listItem} ${selected?.id === p.id ? styles.listItemActive : ''}`}
                  onClick={() => selectPeriod(p)}
                >
                  <div className={styles.listTop}>
                    <span className={styles.periodRange}>
                      {p.periodStart} – {p.periodEnd}
                    </span>
                    <StatusBadge status={p.status} />
                  </div>
                  <p className={styles.employeeName}>{p.employeeName}</p>
                </li>
              ))}
            </ul>

            {selected && (
              <div className={styles.detail}>
                <div className={styles.detailHeader}>
                  <div>
                    <h2>{selected.employeeName}</h2>
                    <p className={styles.detailMeta}>{selected.periodStart} – {selected.periodEnd}</p>
                  </div>
                  <StatusBadge status={selected.status} />
                </div>

                <table className={styles.table}>
                  <thead>
                    <tr>
                      <th>Dato</th>
                      <th>Sag</th>
                      <th>Timer</th>
                      <th>Note</th>
                    </tr>
                  </thead>
                  <tbody>
                    {selected.entries.length === 0 && (
                      <tr><td colSpan={4} className={styles.emptyTable}>Ingen poster</td></tr>
                    )}
                    {selected.entries.map(e => (
                      <tr key={e.id}>
                        <td>{e.date}</td>
                        <td>{e.caseName}</td>
                        <td>{e.hours}</td>
                        <td>{e.note ?? '—'}</td>
                      </tr>
                    ))}
                  </tbody>
                  <tfoot>
                    <tr>
                      <td colSpan={2}><strong>Total</strong></td>
                      <td><strong>{selected.entries.reduce((s, e) => s + e.hours, 0).toFixed(2)}</strong></td>
                      <td />
                    </tr>
                  </tfoot>
                </table>

                {selected.status === 'Submitted' && (
                  <div className={styles.actions}>
                    <button
                      className={styles.approveBtn}
                      onClick={handleApprove}
                      disabled={actionLoading}
                    >
                      {actionLoading ? '…' : 'Godkend'}
                    </button>

                    {!showRejectForm
                      ? (
                        <button
                          className={styles.rejectBtn}
                          onClick={() => setShowRejectForm(true)}
                          disabled={actionLoading}
                        >
                          Afvis
                        </button>
                      )
                      : (
                        <div className={styles.rejectForm}>
                          <textarea
                            className={styles.rejectInput}
                            placeholder="Begrund afvisningen…"
                            value={rejectNote}
                            onChange={e => setRejectNote(e.target.value)}
                            rows={2}
                          />
                          <div className={styles.rejectActions}>
                            <button
                              className={styles.rejectConfirmBtn}
                              onClick={handleReject}
                              disabled={!rejectNote.trim() || actionLoading}
                            >
                              Bekræft afvisning
                            </button>
                            <button
                              className={styles.cancelBtn}
                              onClick={() => setShowRejectForm(false)}
                            >
                              Annuller
                            </button>
                          </div>
                        </div>
                      )}
                  </div>
                )}

                {selected.status === 'Approved' && selected.approvedAt && (
                  <p className={styles.approvedNote}>
                    Godkendt {new Date(selected.approvedAt).toLocaleDateString('da-DK')}
                  </p>
                )}
              </div>
            )}
          </div>
        )}
    </div>
  )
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
