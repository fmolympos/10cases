import { FormEvent, useEffect, useState } from 'react'
import { employeeTypesApi, type EmployeeTypeDto } from '../api/employeeTypes'
import styles from './EmployeeTypes.module.css'

export default function EmployeeTypes() {
  const [types,   setTypes]   = useState<EmployeeTypeDto[]>([])
  const [loading, setLoading] = useState(true)
  const [error,   setError]   = useState<string | null>(null)
  const [modal,   setModal]   = useState<'create' | EmployeeTypeDto | null>(null)

  useEffect(() => { load() }, [])

  async function load() {
    setLoading(true); setError(null)
    try { setTypes(await employeeTypesApi.list()) }
    catch (e: any) { setError(e.message) }
    finally { setLoading(false) }
  }

  async function handleDelete(et: EmployeeTypeDto) {
    if (!confirm(`Delete "${et.name}"?`)) return
    try {
      await employeeTypesApi.delete(et.id)
      setTypes(prev => prev.filter(x => x.id !== et.id))
    } catch (e: any) { setError(e.message) }
  }

  return (
    <div className={styles.page}>
      <div className={styles.header}>
        <div>
          <h1 className={styles.title}>Employee types</h1>
          <p className={styles.subtitle}>Define the types that can be assigned to employees and managers.</p>
        </div>
        <button className={styles.newBtn} onClick={() => setModal('create')}>
          + New type
        </button>
      </div>

      {error && <p className={styles.error}>{error}</p>}

      {loading ? <p className={styles.status}>Loading…</p> : (
        <div className={styles.tableWrap}>
          <table className={styles.table}>
            <thead>
              <tr>
                <th>Name</th>
                <th>Description</th>
                <th>Status</th>
                <th></th>
              </tr>
            </thead>
            <tbody>
              {types.length === 0 && (
                <tr><td colSpan={4} className={styles.empty}>No employee types yet</td></tr>
              )}
              {types.map(et => (
                <tr key={et.id} className={!et.isActive ? styles.inactive : ''}>
                  <td className={styles.typeName}>{et.name}</td>
                  <td className={styles.desc}>{et.description ?? <span className={styles.muted}>—</span>}</td>
                  <td>
                    <span className={et.isActive ? styles.badgeActive : styles.badgeInactive}>
                      {et.isActive ? 'Active' : 'Inactive'}
                    </span>
                  </td>
                  <td>
                    <div className={styles.rowActions}>
                      <button className={styles.editBtn} onClick={() => setModal(et)}>Edit</button>
                      <button className={styles.deleteBtn} onClick={() => handleDelete(et)}>Delete</button>
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {modal !== null && (
        <EmployeeTypeModal
          existing={modal === 'create' ? undefined : modal}
          onSaved={saved => {
            setTypes(prev =>
              prev.some(x => x.id === saved.id)
                ? prev.map(x => x.id === saved.id ? saved : x)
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

// ── Create / edit modal ──────────────────────────────────────────────────────

function EmployeeTypeModal({ existing, onSaved, onClose }: {
  existing?: EmployeeTypeDto
  onSaved: (et: EmployeeTypeDto) => void
  onClose: () => void
}) {
  const isEdit = !!existing
  const [name,        setName]        = useState(existing?.name ?? '')
  const [description, setDescription] = useState(existing?.description ?? '')
  const [isActive,    setIsActive]    = useState(existing?.isActive ?? true)
  const [saving, setSaving] = useState(false)
  const [error,  setError]  = useState<string | null>(null)

  async function handleSubmit(e: FormEvent) {
    e.preventDefault(); setError(null); setSaving(true)
    try {
      const saved = isEdit
        ? await employeeTypesApi.update(existing!.id, { name, description: description || undefined, isActive })
        : await employeeTypesApi.create({ name, description: description || undefined })
      onSaved(saved)
    } catch (e: any) { setError(e.message) }
    finally { setSaving(false) }
  }

  return (
    <div className={styles.backdrop} onClick={e => { if (e.target === e.currentTarget) onClose() }}>
      <div className={styles.modal}>
        <h2 className={styles.modalTitle}>{isEdit ? 'Edit employee type' : 'New employee type'}</h2>

        <form onSubmit={handleSubmit} className={styles.form}>
          <label className={styles.label}>
            Name *
            <input className={styles.input} value={name}
              onChange={e => setName(e.target.value)} required autoFocus />
          </label>

          <label className={styles.label}>
            Description
            <input className={styles.input} value={description}
              onChange={e => setDescription(e.target.value)}
              placeholder="Optional" />
          </label>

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
    </div>
  )
}
