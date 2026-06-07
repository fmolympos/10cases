import { useEffect, useState } from 'react'
import { salaryPartsApi, type AssignmentItem, type SalaryPartDto, type UserSalaryPartDto } from '../api/salaryParts'
import { tenantUsersApi, type UserDto } from '../api/tenantUsers'
import { useAuth } from '../context/AuthContext'
import styles from './SalaryPartAssignments.module.css'

// ── Types ────────────────────────────────────────────────────────────────────

interface UserWithAssignments extends UserDto {
  /** null = still loading */
  assignments: UserSalaryPartDto[] | null
}

// ── Page ─────────────────────────────────────────────────────────────────────

export default function SalaryPartAssignments() {
  const { user } = useAuth()
  const tenantId = user?.tenantId ?? ''

  const [allParts,   setAllParts]   = useState<SalaryPartDto[]>([])
  const [employees,  setEmployees]  = useState<UserWithAssignments[]>([])
  const [loading,    setLoading]    = useState(true)
  const [error,      setError]      = useState<string | null>(null)
  const [editModal,  setEditModal]  = useState<UserWithAssignments | null>(null)

  useEffect(() => { load() }, [])

  async function load() {
    setLoading(true); setError(null)
    try {
      const [parts, users] = await Promise.all([
        salaryPartsApi.list(),
        tenantUsersApi.listUsers(tenantId),
      ])
      setAllParts(parts)

      const filtered = users.filter(
        u => u.isActive && (u.role === 'Employee' || u.role === 'Manager')
      )
      const initial: UserWithAssignments[] = filtered.map(u => ({ ...u, assignments: null }))
      setEmployees(initial)
      setLoading(false)

      // Fetch each user's assignments in parallel
      await Promise.all(
        filtered.map(u =>
          salaryPartsApi.getForUser(u.id)
            .then(a => setEmployees(prev => prev.map(r => r.id === u.id ? { ...r, assignments: a } : r)))
            .catch(()  => setEmployees(prev => prev.map(r => r.id === u.id ? { ...r, assignments: [] } : r)))
        )
      )
    } catch (e: any) {
      setError(e.message)
      setLoading(false)
    }
  }

  function handleSaved(userId: string, newAssignments: UserSalaryPartDto[]) {
    setEmployees(prev =>
      prev.map(r => r.id === userId ? { ...r, assignments: newAssignments } : r)
    )
  }

  return (
    <div className={styles.page}>
      <div className={styles.pageHeader}>
        <h1 className={styles.title}>Employee assignments</h1>
        <p className={styles.subtitle}>
          Salary parts assigned to each employee. Prices can be overridden per employee.
        </p>
      </div>

      {error && <p className={styles.error}>{error}</p>}

      {loading ? <p className={styles.status}>Loading…</p> : (
        <div className={styles.tableWrap}>
          <table className={styles.table}>
            <thead>
              <tr>
                <th>Employee</th>
                <th>Role</th>
                <th>Assigned salary parts</th>
                <th></th>
              </tr>
            </thead>
            <tbody>
              {employees.length === 0 && (
                <tr><td colSpan={4} className={styles.empty}>No active employees or managers found</td></tr>
              )}
              {employees.map(u => (
                <tr key={u.id}>
                  <td>
                    <div className={styles.userName}>{u.fullName}</div>
                    <div className={styles.userEmail}>{u.email}</div>
                  </td>
                  <td className={styles.role}>{u.role}</td>
                  <td>
                    <AssignmentChips assignments={u.assignments} />
                  </td>
                  <td>
                    <button className={styles.editBtn} onClick={() => setEditModal(u)}>
                      Edit
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {editModal && (
        <AssignModal
          employee={editModal}
          allParts={allParts}
          onSaved={updated => { handleSaved(editModal.id, updated); setEditModal(null) }}
          onClose={() => setEditModal(null)}
        />
      )}
    </div>
  )
}

// ── Inline chip display for the table ────────────────────────────────────────

function AssignmentChips({ assignments }: { assignments: UserSalaryPartDto[] | null }) {
  if (assignments === null) return <span className={styles.loading}>Loading…</span>
  if (assignments.length === 0) return <span className={styles.noparts}>None assigned</span>

  return (
    <div className={styles.chipRow}>
      {assignments.map(a => {
        const costOverridden  = a.costPrice  !== a.defaultCostPrice
        const salesOverridden = a.salesPrice !== a.defaultSalesPrice
        const hasOverride = costOverridden || salesOverridden
        return (
          <span
            key={a.salaryPartId}
            className={`${styles.chip} ${hasOverride ? styles.chipOverride : ''}`}
            title={[
              `Cost: ${fmt(a.costPrice)}${costOverridden ? ` (default: ${fmt(a.defaultCostPrice)})` : ''}`,
              `Sales: ${fmt(a.salesPrice)}${salesOverridden ? ` (default: ${fmt(a.defaultSalesPrice)})` : ''}`,
            ].join('\n')}
          >
            {a.name}
            {hasOverride && <span className={styles.chipDot} title="Price overridden">✱</span>}
          </span>
        )
      })}
    </div>
  )
}

// ── Assignment + price-override modal ────────────────────────────────────────

interface RowState {
  salaryPartId: string
  name: string
  defaultCostPrice: number
  defaultSalesPrice: number
  checked: boolean
  costPrice: string   // string so the input is controlled
  salesPrice: string
}

function AssignModal({ employee, allParts, onSaved, onClose }: {
  employee: UserWithAssignments
  allParts: SalaryPartDto[]
  onSaved: (updated: UserSalaryPartDto[]) => void
  onClose: () => void
}) {
  const existingMap = new Map(
    (employee.assignments ?? []).map(a => [a.salaryPartId, a])
  )

  const [rows, setRows] = useState<RowState[]>(() =>
    allParts.filter(p => p.isActive).map(p => {
      const existing = existingMap.get(p.id)
      return {
        salaryPartId:     p.id,
        name:             p.name,
        defaultCostPrice:  p.costPrice,
        defaultSalesPrice: p.salesPrice,
        checked:    !!existing,
        costPrice:  String(existing?.costPrice  ?? p.costPrice),
        salesPrice: String(existing?.salesPrice ?? p.salesPrice),
      }
    })
  )

  const [saving, setSaving] = useState(false)
  const [error,  setError]  = useState<string | null>(null)

  function toggleRow(id: string) {
    setRows(prev => prev.map(r =>
      r.salaryPartId === id ? { ...r, checked: !r.checked } : r
    ))
  }

  function setPrice(id: string, field: 'costPrice' | 'salesPrice', val: string) {
    setRows(prev => prev.map(r =>
      r.salaryPartId === id ? { ...r, [field]: val } : r
    ))
  }

  function resetToDefault(id: string) {
    setRows(prev => prev.map(r =>
      r.salaryPartId === id
        ? { ...r, costPrice: String(r.defaultCostPrice), salesPrice: String(r.defaultSalesPrice) }
        : r
    ))
  }

  async function handleSave() {
    setSaving(true); setError(null)
    try {
      const assignments: AssignmentItem[] = rows
        .filter(r => r.checked)
        .map(r => ({
          salaryPartId: r.salaryPartId,
          costPrice:    parseFloat(r.costPrice)  || r.defaultCostPrice,
          salesPrice:   parseFloat(r.salesPrice) || r.defaultSalesPrice,
        }))
      const updated = await salaryPartsApi.setForUser(employee.id, assignments)
      onSaved(updated)
    } catch (e: any) {
      setError(e.message)
    } finally {
      setSaving(false)
    }
  }

  const checkedCount = rows.filter(r => r.checked).length

  return (
    <div className={styles.backdrop} onClick={e => { if (e.target === e.currentTarget) onClose() }}>
      <div className={styles.modal}>
        <h2 className={styles.modalTitle}>Salary part assignments</h2>
        <p className={styles.modalSub}>{employee.fullName} · {employee.email}</p>

        {rows.length === 0 && (
          <p className={styles.empty}>No active salary parts defined yet.</p>
        )}

        <div className={styles.partList}>
          {rows.map(r => (
            <div key={r.salaryPartId} className={`${styles.partRow} ${r.checked ? styles.partRowActive : ''}`}>
              {/* Checkbox + name */}
              <label className={styles.partCheckLabel}>
                <input
                  type="checkbox"
                  checked={r.checked}
                  onChange={() => toggleRow(r.salaryPartId)}
                />
                <span className={styles.partName}>{r.name}</span>
              </label>

              {/* Price fields — only shown when checked */}
              {r.checked && (
                <div className={styles.priceFields}>
                  <label className={styles.priceLabel}>
                    <span>Cost price</span>
                    <input
                      type="number" step="0.01" min="0"
                      className={styles.priceInput}
                      value={r.costPrice}
                      onChange={e => setPrice(r.salaryPartId, 'costPrice', e.target.value)}
                    />
                    {parseFloat(r.costPrice) !== r.defaultCostPrice && (
                      <span className={styles.defaultHint}>default: {fmt(r.defaultCostPrice)}</span>
                    )}
                  </label>
                  <label className={styles.priceLabel}>
                    <span>Sales price</span>
                    <input
                      type="number" step="0.01" min="0"
                      className={styles.priceInput}
                      value={r.salesPrice}
                      onChange={e => setPrice(r.salaryPartId, 'salesPrice', e.target.value)}
                    />
                    {parseFloat(r.salesPrice) !== r.defaultSalesPrice && (
                      <span className={styles.defaultHint}>default: {fmt(r.defaultSalesPrice)}</span>
                    )}
                  </label>
                  {(parseFloat(r.costPrice) !== r.defaultCostPrice ||
                    parseFloat(r.salesPrice) !== r.defaultSalesPrice) && (
                    <button
                      type="button"
                      className={styles.resetBtn}
                      onClick={() => resetToDefault(r.salaryPartId)}
                      title="Reset to default prices"
                    >
                      ↺ Reset
                    </button>
                  )}
                </div>
              )}
            </div>
          ))}
        </div>

        {error && <p className={styles.formError}>{error}</p>}

        <div className={styles.modalActions}>
          <button className={styles.saveBtn} onClick={handleSave} disabled={saving}>
            {saving ? 'Saving…' : `Save (${checkedCount} assigned)`}
          </button>
          <button className={styles.cancelBtn} onClick={onClose}>Cancel</button>
        </div>
      </div>
    </div>
  )
}

function fmt(n: number) {
  return n.toLocaleString('en-GB', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
}
