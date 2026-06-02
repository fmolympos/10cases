import { useEffect, useState } from 'react'
import { periodsApi, type Period, type PeriodDetail } from '../api/timeEntries'
import styles from './MySubmissions.module.css'

export default function MySubmissions() {
  const [periods, setPeriods] = useState<Period[]>([])
  const [selected, setSelected] = useState<PeriodDetail | null>(null)
  const [loading, setLoading] = useState(true)
  const [detailLoading, setDetailLoading] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    periodsApi.listMine()
      .then(setPeriods)
      .catch(err => setError(err.message))
      .finally(() => setLoading(false))
  }, [])

  async function selectPeriod(p: Period) {
    setDetailLoading(true)
    try {
      const detail = await periodsApi.get(p.id)
      setSelected(detail)
    } catch (err: any) {
      setError(err.message)
    } finally {
      setDetailLoading(false)
    }
  }

  if (loading) return <p className={styles.status}>Henter perioder…</p>
  if (error) return <p className={`${styles.status} ${styles.err}`}>{error}</p>

  return (
    <div className={styles.page}>
      <h1 className={styles.title}>Mine perioder</h1>

      {periods.length === 0 && (
        <p className={styles.empty}>Ingen perioder endnu. Registrer timer for at starte.</p>
      )}

      <div className={styles.layout}>
        <ul className={styles.list}>
          {periods.map(p => (
            <li
              key={p.id}
              className={`${styles.listItem} ${selected?.id === p.id ? styles.listItemActive : ''}`}
              onClick={() => selectPeriod(p)}
            >
              <div className={styles.listItemHeader}>
                <span className={styles.periodRange}>
                  {p.periodStart} – {p.periodEnd}
                </span>
                <StatusBadge status={p.status} />
              </div>
              {p.rejectionNote && (
                <p className={styles.rejection}>Afvist: {p.rejectionNote}</p>
              )}
            </li>
          ))}
        </ul>

        {selected && (
          <div className={styles.detail}>
            <div className={styles.detailHeader}>
              <h2>{selected.periodStart} – {selected.periodEnd}</h2>
              <StatusBadge status={selected.status} />
            </div>

            {selected.rejectionNote && (
              <p className={styles.rejectionDetail}>Afvisningsårsag: {selected.rejectionNote}</p>
            )}

            {detailLoading
              ? <p>Henter…</p>
              : (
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
                      <td>
                        <strong>
                          {selected.entries.reduce((s, e) => s + e.hours, 0).toFixed(2)}
                        </strong>
                      </td>
                      <td />
                    </tr>
                  </tfoot>
                </table>
              )}
          </div>
        )}
      </div>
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
