import { FormEvent, useEffect, useState } from 'react'
import { casesApi, STATUS_LABELS, type CaseDto, type CaseStatus } from '../api/cases'
import { departmentsApi, type Department } from '../api/departments'
import styles from './Cases.module.css'

const ALL_STATUSES: CaseStatus[] = ['NotStarted', 'Active', 'Paused', 'Archived']

const STATUS_COLORS: Record<CaseStatus, string> = {
  NotStarted: styles.statusNotStarted,
  Active:     styles.statusActive,
  Paused:     styles.statusPaused,
  Archived:   styles.statusArchived,
}

export default function Cases() {
  const [cases,       setCases]       = useState<CaseDto[]>([])
  const [departments, setDepartments] = useState<Department[]>([])
  const [loading,     setLoading]     = useState(true)
  const [error,       setError]       = useState<string | null>(null)
  const [modal,       setModal]       = useState<'create' | CaseDto | null>(null)
  const [filter,      setFilter]      = useState<CaseStatus | ''>('')

  useEffect(() => { load() }, [])

  async function load() {
    setLoading(true); setError(null)
    try {
      const [c, d] = await Promise.all([casesApi.list(), departmentsApi.list()])
      setCases(c)
      setDepartments(d)
    }
    catch (e: any) { setError(e.message) }
    finally { setLoading(false) }
  }

  async function handleDelete(c: CaseDto) {
    if (!confirm(`Delete "${c.caseNo} — ${c.name}"?\n\nThis cannot be undone. Cases with time entries cannot be deleted; archive them instead.`))
      return
    try {
      await casesApi.delete(c.id)
      setCases(prev => prev.filter(x => x.id !== c.id))
    } catch (e: any) {
      setError(e.message)
    }
  }

  const displayed = filter ? cases.filter(c => c.status === filter) : cases

  return (
    <div className={styles.page}>
      <div className={styles.topBar}>
        <h1 className={styles.title}>Cases</h1>
        <div className={styles.topActions}>
          <select
            className={styles.filterSelect}
            value={filter}
            onChange={e => setFilter(e.target.value as CaseStatus | '')}
          >
            <option value="">All statuses</option>
            {ALL_STATUSES.map(s => (
              <option key={s} value={s}>{STATUS_LABELS[s]}</option>
            ))}
          </select>
          <button className={styles.newBtn} onClick={() => setModal('create')}>
            + New case
          </button>
        </div>
      </div>

      {error && <p className={styles.error}>{error}</p>}

      {loading
        ? <p className={styles.status}>Loading…</p>
        : (
          <div className={styles.tableWrap}>
            <table className={styles.table}>
              <thead>
                <tr>
                  <th>Case no.</th>
                  <th>Name</th>
                  <th>Departments</th>
                  <th>Start</th>
                  <th>End</th>
                  <th>Status</th>
                  <th></th>
                </tr>
              </thead>
              <tbody>
                {displayed.length === 0 && (
                  <tr><td colSpan={7} className={styles.empty}>No cases found</td></tr>
                )}
                {displayed.map(c => (
                  <tr key={c.id} className={c.status === 'Archived' ? styles.archived : ''}>
                    <td className={styles.caseNo}>{c.caseNo}</td>
                    <td className={styles.caseName}>{c.name}</td>
                    <td className={styles.depts}>
                      {c.departments.length === 0
                        ? <span className={styles.noDepot}>—</span>
                        : c.departments.map(d => (
                          <span key={d.id} className={styles.deptChip}>{d.name}</span>
                        ))}
                    </td>
                    <td className={styles.date}>{c.startDate ? fmtDate(c.startDate) : '—'}</td>
                    <td className={styles.date}>{c.endDate   ? fmtDate(c.endDate)   : '—'}</td>
                    <td>
                      <span className={`${styles.statusBadge} ${STATUS_COLORS[c.status]}`}>
                        {STATUS_LABELS[c.status]}
                      </span>
                    </td>
                    <td>
                      <div className={styles.rowActions}>
                        <button className={styles.editBtn} onClick={() => setModal(c)}>
                          Edit
                        </button>
                        <button
                          className={styles.deleteBtn}
                          onClick={() => handleDelete(c)}
                        >
                          Delete
                        </button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}

      {modal !== null && (
        <CaseModal
          existing={modal === 'create' ? undefined : modal}
          allDepartments={departments}
          onSaved={saved => {
            setCases(prev =>
              prev.some(c => c.id === saved.id)
                ? prev.map(c => c.id === saved.id ? saved : c)
                : [saved, ...prev]
            )
            setModal(null)
          }}
          onClose={() => setModal(null)}
        />
      )}
    </div>
  )
}

// ── Create / Edit modal ────────────────────────────────────────────────────────

function CaseModal({
  existing,
  allDepartments,
  onSaved,
  onClose,
}: {
  existing?: CaseDto
  allDepartments: Department[]
  onSaved: (c: CaseDto) => void
  onClose: () => void
}) {
  const isEdit = !!existing
  const [caseNo,       setCaseNo]      = useState(existing?.caseNo      ?? '')
  const [name,         setName]        = useState(existing?.name        ?? '')
  const [description,  setDescription] = useState(existing?.description ?? '')
  const [startDate,    setStartDate]   = useState(toInputDate(existing?.startDate))
  const [endDate,      setEndDate]     = useState(toInputDate(existing?.endDate))
  const [status,       setStatus]      = useState<CaseStatus>(existing?.status ?? 'NotStarted')
  const [selectedDepts, setSelectedDepts] = useState<Set<string>>(
    () => new Set(existing?.departments.map(d => d.id) ?? [])
  )
  const [saving, setSaving] = useState(false)
  const [error,  setError]  = useState<string | null>(null)

  function toggleDept(id: string) {
    setSelectedDepts(prev => {
      const next = new Set(prev)
      next.has(id) ? next.delete(id) : next.add(id)
      return next
    })
  }

  async function handleSubmit(e: FormEvent) {
    e.preventDefault(); setError(null); setSaving(true)
    try {
      const body = {
        caseNo,
        name,
        description:   description || null,
        startDate:     startDate || null,
        endDate:       endDate   || null,
        departmentIds: [...selectedDepts],
      }
      const saved = isEdit
        ? await casesApi.update(existing!.id, { ...body, status })
        : await casesApi.create(body)
      onSaved(saved)
    } catch (e: any) {
      setError(e.message)
    } finally {
      setSaving(false)
    }
  }

  return (
    <div className={styles.backdrop} onClick={e => { if (e.target === e.currentTarget) onClose() }}>
      <div className={styles.modal}>
        <h2 className={styles.modalTitle}>
          {isEdit ? `Edit ${existing!.caseNo}` : 'New case'}
        </h2>

        <form onSubmit={handleSubmit} className={styles.form}>
          <div className={styles.row}>
            <label className={styles.label}>
              Case no. *
              <input
                className={styles.input}
                value={caseNo}
                onChange={e => setCaseNo(e.target.value)}
                required
                placeholder="CASE-011"
                autoFocus={!isEdit}
              />
            </label>

            <label className={styles.label}>
              Name *
              <input
                className={styles.input}
                value={name}
                onChange={e => setName(e.target.value)}
                required
                placeholder="Project name"
              />
            </label>
          </div>

          <label className={styles.label}>
            Description
            <textarea
              className={styles.textarea}
              value={description}
              onChange={e => setDescription(e.target.value)}
              rows={2}
              placeholder="Optional description"
            />
          </label>

          <div className={styles.row}>
            <label className={styles.label}>
              Start date
              <input
                type="date"
                className={styles.input}
                value={startDate}
                onChange={e => setStartDate(e.target.value)}
              />
            </label>

            <label className={styles.label}>
              End date
              <input
                type="date"
                className={styles.input}
                value={endDate}
                onChange={e => setEndDate(e.target.value)}
              />
            </label>
          </div>

          {allDepartments.length > 0 && (
            <div className={styles.label}>
              Departments
              <div className={styles.deptCheckList}>
                {allDepartments.map(d => (
                  <label key={d.id} className={styles.checkItem}>
                    <input
                      type="checkbox"
                      checked={selectedDepts.has(d.id)}
                      onChange={() => toggleDept(d.id)}
                    />
                    {d.name}
                  </label>
                ))}
              </div>
            </div>
          )}

          {isEdit && (
            <label className={styles.label}>
              Status
              <select
                className={styles.input}
                value={status}
                onChange={e => setStatus(e.target.value as CaseStatus)}
              >
                {ALL_STATUSES.map(s => (
                  <option key={s} value={s}>{STATUS_LABELS[s]}</option>
                ))}
              </select>
            </label>
          )}

          {error && <p className={styles.formError}>{error}</p>}

          <div className={styles.modalActions}>
            <button type="submit" className={styles.saveBtn} disabled={saving}>
              {saving ? 'Saving…' : isEdit ? 'Save changes' : 'Create case'}
            </button>
            <button type="button" className={styles.cancelBtn} onClick={onClose}>
              Cancel
            </button>
          </div>
        </form>
      </div>
    </div>
  )
}

// ── Helpers ────────────────────────────────────────────────────────────────────

function fmtDate(iso: string): string {
  return new Date(iso).toLocaleDateString('en-GB', {
    day: '2-digit', month: 'short', year: 'numeric',
  })
}

function toInputDate(iso?: string | null): string {
  if (!iso) return ''
  return iso.slice(0, 10)
}
