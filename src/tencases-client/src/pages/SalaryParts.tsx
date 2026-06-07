import { FormEvent, useEffect, useState } from 'react'
import { salaryPartsApi, type SalaryPartDto } from '../api/salaryParts'
import styles from './SalaryParts.module.css'

export default function SalaryParts() {
  const [parts,   setParts]   = useState<SalaryPartDto[]>([])
  const [loading, setLoading] = useState(true)
  const [error,   setError]   = useState<string | null>(null)
  const [modal,   setModal]   = useState<'create' | SalaryPartDto | null>(null)

  useEffect(() => { load() }, [])

  async function load() {
    setLoading(true); setError(null)
    try { setParts(await salaryPartsApi.list()) }
    catch (e: any) { setError(e.message) }
    finally { setLoading(false) }
  }

  async function handleDelete(p: SalaryPartDto) {
    if (!confirm(`Delete "${p.name}"?`)) return
    try {
      await salaryPartsApi.delete(p.id)
      setParts(prev => prev.filter(x => x.id !== p.id))
    } catch (e: any) { setError(e.message) }
  }

  return (
    <div className={styles.page}>
      <div className={styles.sectionHeader}>
        <h1 className={styles.title}>Salary parts</h1>
        <button className={styles.newBtn} onClick={() => setModal('create')}>
          + New salary part
        </button>
      </div>

      {error && <p className={styles.error}>{error}</p>}

      {loading ? <p className={styles.status}>Loading…</p> : (
        <div className={styles.tableWrap}>
          <table className={styles.table}>
            <thead>
              <tr>
                <th>Name</th>
                <th className={styles.num}>Cost price</th>
                <th className={styles.num}>Sales price</th>
                <th>Status</th>
                <th></th>
              </tr>
            </thead>
            <tbody>
              {parts.length === 0 && (
                <tr><td colSpan={5} className={styles.empty}>No salary parts yet</td></tr>
              )}
              {parts.map(p => (
                <tr key={p.id} className={!p.isActive ? styles.inactive : ''}>
                  <td className={styles.partName}>{p.name}</td>
                  <td className={styles.num}>{fmt(p.costPrice)}</td>
                  <td className={styles.num}>{fmt(p.salesPrice)}</td>
                  <td>
                    <span className={p.isActive ? styles.badgeActive : styles.badgeInactive}>
                      {p.isActive ? 'Active' : 'Inactive'}
                    </span>
                  </td>
                  <td>
                    <div className={styles.rowActions}>
                      <button className={styles.editBtn} onClick={() => setModal(p)}>Edit</button>
                      <button className={styles.deleteBtn} onClick={() => handleDelete(p)}>Delete</button>
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {modal !== null && (
        <SalaryPartModal
          existing={modal === 'create' ? undefined : modal}
          onSaved={saved => {
            setParts(prev =>
              prev.some(p => p.id === saved.id)
                ? prev.map(p => p.id === saved.id ? saved : p)
                : [...prev, saved]
            )
            setModal(null)
          }}
          onClose={() => setModal(null)}
        />
      )}
    </div>
  )
}

// ── Create / edit modal ─────────────────────────────────────────────────────

function SalaryPartModal({ existing, onSaved, onClose }: {
  existing?: SalaryPartDto
  onSaved: (p: SalaryPartDto) => void
  onClose: () => void
}) {
  const isEdit = !!existing
  const [name,       setName]       = useState(existing?.name       ?? '')
  const [costPrice,  setCostPrice]  = useState(existing?.costPrice  ?? 0)
  const [salesPrice, setSalesPrice] = useState(existing?.salesPrice ?? 0)
  const [isActive,   setIsActive]   = useState(existing?.isActive   ?? true)
  const [saving, setSaving] = useState(false)
  const [error,  setError]  = useState<string | null>(null)

  async function handleSubmit(e: FormEvent) {
    e.preventDefault(); setError(null); setSaving(true)
    try {
      const saved = isEdit
        ? await salaryPartsApi.update(existing!.id, { name, costPrice, salesPrice, isActive })
        : await salaryPartsApi.create({ name, costPrice, salesPrice })
      onSaved(saved)
    } catch (e: any) { setError(e.message) }
    finally { setSaving(false) }
  }

  return (
    <Backdrop onClose={onClose}>
      <div className={styles.modal}>
        <h2 className={styles.modalTitle}>{isEdit ? 'Edit salary part' : 'New salary part'}</h2>
        <form onSubmit={handleSubmit} className={styles.form}>
          <label className={styles.label}>
            Name *
            <input className={styles.input} value={name}
              onChange={e => setName(e.target.value)} required autoFocus />
          </label>

          <div className={styles.row}>
            <label className={styles.label}>
              Cost price *
              <input type="number" className={styles.input} value={costPrice}
                step="0.01" min="0"
                onChange={e => setCostPrice(parseFloat(e.target.value) || 0)} required />
            </label>
            <label className={styles.label}>
              Sales price *
              <input type="number" className={styles.input} value={salesPrice}
                step="0.01" min="0"
                onChange={e => setSalesPrice(parseFloat(e.target.value) || 0)} required />
            </label>
          </div>

          {isEdit && (
            <label className={styles.checkLabel}>
              <input type="checkbox" checked={isActive}
                onChange={e => setIsActive(e.target.checked)} />
              Active
            </label>
          )}

          {error && <p className={styles.formError}>{error}</p>}

          <div className={styles.modalActions}>
            <button type="submit" className={styles.saveBtn} disabled={saving}>
              {saving ? 'Saving…' : isEdit ? 'Save changes' : 'Create'}
            </button>
            <button type="button" className={styles.cancelBtn} onClick={onClose}>Cancel</button>
          </div>
        </form>
      </div>
    </Backdrop>
  )
}

function Backdrop({ children, onClose }: { children: React.ReactNode; onClose: () => void }) {
  return (
    <div className={styles.backdrop} onClick={e => { if (e.target === e.currentTarget) onClose() }}>
      {children}
    </div>
  )
}

function fmt(n: number) {
  return n.toLocaleString('en-GB', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
}
