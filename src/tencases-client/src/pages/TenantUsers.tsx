import { FormEvent, useEffect, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { tenantUsersApi, type Department, type UserDto, type UserRole } from '../api/tenantUsers'
import { employeeTypesApi, type EmployeeTypeDto } from '../api/employeeTypes'
import { tenantsApi } from '../api/tenants'
import { useAuth, type AppRole } from '../context/AuthContext'
import styles from './TenantUsers.module.css'

const ALL_ROLE_LABELS: Record<UserRole, string> = {
  Employee:   'Medarbejder',
  Manager:    'Manager',
  TenantAdmin:'Tenant Admin',
  SuperAdmin: 'Super Admin',
}

export default function TenantUsers() {
  const { tenantId } = useParams<{ tenantId: string }>()
  const navigate = useNavigate()
  const { assignableRoles, user: authUser } = useAuth()
  const isSuperAdmin = authUser?.appRole === 'SuperAdmin'

  const [tenantName,     setTenantName]     = useState('')
  const [users,          setUsers]          = useState<UserDto[]>([])
  const [departments,    setDepartments]    = useState<Department[]>([])
  const [employeeTypes,  setEmployeeTypes]  = useState<EmployeeTypeDto[]>([])
  const [loading,        setLoading]        = useState(true)
  const [error,          setError]          = useState<string | null>(null)

  // modal state
  const [modal,        setModal]        = useState<'create' | 'edit' | 'password' | 'dept' | null>(null)
  const [editTarget,   setEditTarget]   = useState<UserDto | null>(null)

  useEffect(() => { loadAll() }, [tenantId])

  async function loadAll() {
    if (!tenantId) return
    setLoading(true)
    setError(null)
    try {
      // getById works for both SuperAdmin and TenantAdmin (own tenant)
      const [tenant, users, depts, types] = await Promise.all([
        tenantsApi.getById(tenantId),
        tenantUsersApi.listUsers(tenantId),
        tenantUsersApi.listDepartments(tenantId),
        employeeTypesApi.list(),
      ])
      setTenantName(tenant.name)
      setUsers(users)
      setDepartments(depts)
      setEmployeeTypes(types.filter(t => t.isActive))
    } catch (e: any) {
      setError(e.message)
    } finally {
      setLoading(false)
    }
  }

  function openEdit(user: UserDto) { setEditTarget(user); setModal('edit') }
  function openPw(user: UserDto)   { setEditTarget(user); setModal('password') }

  async function handleToggleActive(user: UserDto) {
    if (!tenantId) return
    const action = user.isActive ? 'spærre' : 'genaktivere'
    if (!confirm(`Vil du ${action} ${user.fullName}?`)) return
    try {
      const { isActive } = await tenantUsersApi.toggleUserActive(tenantId, user.id)
      setUsers(prev => prev.map(u => u.id === user.id ? { ...u, isActive } : u))
    } catch (e: any) { setError(e.message) }
  }

  async function handleDelete(user: UserDto) {
    if (!tenantId) return
    if (!confirm(`Slet ${user.fullName} permanent? Denne handling kan ikke fortrydes.`)) return
    try {
      const result = await tenantUsersApi.deleteUser(tenantId, user.id) as any
      if (result?.softDeleted) {
        // Had time entries — soft deleted (isActive = false)
        setUsers(prev => prev.map(u => u.id === user.id ? { ...u, isActive: false } : u))
      } else {
        setUsers(prev => prev.filter(u => u.id !== user.id))
      }
    } catch (e: any) { setError(e.message) }
  }

  function closeModal() { setModal(null); setEditTarget(null) }

  return (
    <div className={styles.page}>
      {/* Breadcrumb — only SuperAdmin can navigate back to the full tenant list */}
      {isSuperAdmin && (
        <div className={styles.breadcrumb}>
          <button className={styles.back} onClick={() => navigate('/tenants')}>← Tenants</button>
          <span className={styles.sep}>/</span>
          <span>{tenantName}</span>
        </div>
      )}

      <div className={styles.topBar}>
        <h1 className={styles.title}>Brugere</h1>
        <div className={styles.topActions}>
          <button className={styles.secondaryBtn} onClick={() => setModal('dept')}>
            + Afdeling
          </button>
          <button className={styles.newBtn} onClick={() => setModal('create')}>
            + Ny bruger
          </button>
        </div>
      </div>

      {error && <p className={styles.error}>{error}</p>}

      {/* Departments chips */}
      {departments.length > 0 && (
        <div className={styles.deptRow}>
          {departments.map(d => (
            <span key={d.id} className={styles.deptChip}>
              {d.name}
              <span className={styles.deptMeta}>
                {d.approvalCycle === 'Monthly' ? 'Månedlig' : 'Ugentlig'} ·{' '}
                {d.entryMethod === 'Daily' ? 'Daglig' : 'Ugeskema'}
              </span>
            </span>
          ))}
        </div>
      )}

      {loading
        ? <p className={styles.status}>Henter brugere…</p>
        : (
          <div className={styles.tableWrap}>
            <table className={styles.table}>
              <thead>
                <tr>
                  <th>Navn</th>
                  <th>Email</th>
                  <th>Rolle</th>
                  <th>Medarbejdertype</th>
                  <th>Afdeling</th>
                  <th>Status</th>
                  <th></th>
                </tr>
              </thead>
              <tbody>
                {users.length === 0 && (
                  <tr><td colSpan={7} className={styles.empty}>Ingen brugere</td></tr>
                )}
                {users
                  // TenantAdmin must not see SuperAdmin accounts
                  .filter(u => isSuperAdmin || u.role !== 'SuperAdmin')
                  .map(u => (
                  <tr key={u.id} className={!u.isActive ? styles.inactive : ''}>
                    <td className={styles.name}>{u.fullName}</td>
                    <td className={styles.email}>{u.email}</td>
                    <td><RoleBadge role={u.role} /></td>
                    <td className={styles.muted}>
                      {u.employeeTypeName ?? <span style={{ color: '#cbd5e1' }}>—</span>}
                    </td>
                    <td className={styles.muted}>
                      {u.departments.length === 0
                        ? '—'
                        : u.departments.map(d => d.name).join(', ')}
                    </td>
                    <td>
                      {u.isActive
                        ? <span className={styles.badgeActive}>Aktiv</span>
                        : <span className={styles.badgeInactive}>Inaktiv</span>}
                    </td>
                    <td>
                      <div className={styles.actions}>
                        <button className={styles.actionBtn} onClick={() => openEdit(u)}>
                          Rediger
                        </button>
                        <button className={styles.actionBtn} onClick={() => openPw(u)}>
                          Nulstil pw
                        </button>
                        <button
                          className={`${styles.actionBtn} ${u.isActive ? styles.blockBtn : styles.activateBtn}`}
                          onClick={() => handleToggleActive(u)}
                        >
                          {u.isActive ? 'Spær' : 'Genaktiver'}
                        </button>
                        <button
                          className={`${styles.actionBtn} ${styles.deleteBtn}`}
                          onClick={() => handleDelete(u)}
                        >
                          Slet
                        </button>
                      </div>
                    </td>
                  </tr>
                  ))}
              </tbody>
            </table>
          </div>
        )}

      {/* Modals */}
      {modal === 'create' && tenantId && (
        <UserFormModal
          tenantId={tenantId}
          departments={departments}
          employeeTypes={employeeTypes}
          assignableRoles={assignableRoles}
          onSaved={u => { setUsers(prev => [u, ...prev]); closeModal() }}
          onClose={closeModal}
        />
      )}
      {modal === 'edit' && editTarget && tenantId && (
        <UserFormModal
          tenantId={tenantId}
          departments={departments}
          employeeTypes={employeeTypes}
          assignableRoles={assignableRoles}
          existing={editTarget}
          onSaved={u => { setUsers(prev => prev.map(x => x.id === u.id ? u : x)); closeModal() }}
          onClose={closeModal}
        />
      )}
      {modal === 'password' && editTarget && tenantId && (
        <PasswordModal
          tenantId={tenantId}
          user={editTarget}
          onClose={closeModal}
        />
      )}
      {modal === 'dept' && tenantId && (
        <DepartmentModal
          tenantId={tenantId}
          onSaved={d => { setDepartments(prev => [...prev, d]); closeModal() }}
          onClose={closeModal}
        />
      )}
    </div>
  )
}

// ── User create / edit modal ───────────────────────────────────────────────────

function UserFormModal({
  tenantId, departments, employeeTypes, assignableRoles, existing, onSaved, onClose,
}: {
  tenantId: string
  departments: Department[]
  employeeTypes: EmployeeTypeDto[]
  assignableRoles: AppRole[]
  existing?: UserDto
  onSaved: (u: UserDto) => void
  onClose: () => void
}) {
  const isEdit = !!existing
  const [fullName,        setFullName]       = useState(existing?.fullName ?? '')
  const [email,           setEmail]          = useState(existing?.email ?? '')
  const [password,        setPassword]       = useState('')
  const [showPassword,    setShowPassword]   = useState(false)
  const [role,            setRole]           = useState<UserRole>(existing?.role ?? 'Employee')
  const [selectedDepts,   setSelectedDepts]  = useState<Set<string>>(
    () => new Set(existing?.departments.map(d => d.id) ?? [])
  )
  const [employeeTypeId,  setEmployeeTypeId] = useState<string>(existing?.employeeTypeId ?? '')
  const [isActive,        setIsActive]       = useState(existing?.isActive ?? true)
  const [saving,  setSaving]  = useState(false)
  const [errors,  setErrors]  = useState<string[]>([])

  function toggleDept(id: string) {
    setSelectedDepts(prev => {
      const next = new Set(prev)
      next.has(id) ? next.delete(id) : next.add(id)
      return next
    })
  }

  async function handleSubmit(e: FormEvent) {
    e.preventDefault()
    setErrors([])
    setSaving(true)
    try {
      let saved: UserDto
      const deptIds = [...selectedDepts]
      const etId = employeeTypeId || undefined
      if (isEdit && existing) {
        saved = await tenantUsersApi.updateUser(tenantId, existing.id, {
          fullName, email, role, departmentIds: deptIds, isActive, employeeTypeId: etId,
        })
      } else {
        saved = await tenantUsersApi.createUser(tenantId, {
          fullName, email, password, role, departmentIds: deptIds, employeeTypeId: etId,
        })
      }
      onSaved(saved)
    } catch (e: any) {
      setErrors(e.data?.errors ?? [e.message])
    } finally {
      setSaving(false)
    }
  }

  return (
    <Backdrop onClose={onClose}>
      <div className={styles.modal}>
        <h2 className={styles.modalTitle}>
          {isEdit ? `Rediger ${existing!.fullName}` : 'Opret ny bruger'}
        </h2>

        <form onSubmit={handleSubmit} className={styles.modalForm}>
          <label className={styles.label}>
            Fulde navn
            <input className={styles.input} value={fullName}
              onChange={e => setFullName(e.target.value)} required />
          </label>

          <label className={styles.label}>
            Email
            <input type="email" className={styles.input} value={email}
              onChange={e => setEmail(e.target.value)} required />
          </label>

          {!isEdit && (
            <label className={styles.label}>
              Adgangskode
              <div className={styles.pwWrap}>
                <input
                  type={showPassword ? 'text' : 'password'}
                  className={styles.input}
                  value={password}
                  onChange={e => setPassword(e.target.value)}
                  required minLength={8}
                  placeholder="Min. 8 tegn"
                />
                <button type="button" className={styles.togglePw}
                  onClick={() => setShowPassword(p => !p)} tabIndex={-1}>
                  {showPassword ? 'Skjul' : 'Vis'}
                </button>
              </div>
            </label>
          )}

          <label className={styles.label}>
            Rolle
            <select className={styles.input} value={role}
              onChange={e => setRole(e.target.value as UserRole)}>
              {assignableRoles.map(r => (
                <option key={r} value={r}>{ALL_ROLE_LABELS[r]}</option>
              ))}
            </select>
          </label>

          {employeeTypes.length > 0 && (
            <label className={styles.label}>
              Medarbejdertype
              <select
                className={styles.input}
                value={employeeTypeId}
                onChange={e => setEmployeeTypeId(e.target.value)}
              >
                <option value="">— Ingen —</option>
                {employeeTypes.map(et => (
                  <option key={et.id} value={et.id}>{et.name}</option>
                ))}
              </select>
            </label>
          )}

          {departments.length > 0 && (
            <div className={styles.label}>
              Departments
              <div className={styles.deptCheckList}>
                {departments.map(d => (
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
            <label className={styles.checkLabel}>
              <input type="checkbox" checked={isActive}
                onChange={e => setIsActive(e.target.checked)} />
              Aktiv bruger
            </label>
          )}

          {errors.length > 0 && (
            <ul className={styles.errorList}>
              {errors.map((e, i) => <li key={i}>{e}</li>)}
            </ul>
          )}

          <div className={styles.modalActions}>
            <button type="submit" className={styles.saveBtn} disabled={saving}>
              {saving ? 'Gemmer…' : isEdit ? 'Gem ændringer' : 'Opret bruger'}
            </button>
            <button type="button" className={styles.cancelBtn} onClick={onClose}>
              Annuller
            </button>
          </div>
        </form>
      </div>
    </Backdrop>
  )
}

// ── Password reset modal ──────────────────────────────────────────────────────

function PasswordModal({ tenantId, user, onClose }: {
  tenantId: string; user: UserDto; onClose: () => void
}) {
  const [password,    setPassword]    = useState('')
  const [showPw,      setShowPw]      = useState(false)
  const [saving,      setSaving]      = useState(false)
  const [done,        setDone]        = useState(false)
  const [errors,      setErrors]      = useState<string[]>([])

  async function handleSubmit(e: FormEvent) {
    e.preventDefault()
    setErrors([])
    setSaving(true)
    try {
      await tenantUsersApi.resetPassword(tenantId, user.id, password)
      setDone(true)
    } catch (e: any) {
      setErrors(e.data?.errors ?? [e.message])
    } finally {
      setSaving(false)
    }
  }

  return (
    <Backdrop onClose={onClose}>
      <div className={styles.modal}>
        <h2 className={styles.modalTitle}>Nulstil adgangskode</h2>
        <p className={styles.modalSub}>{user.fullName} · {user.email}</p>

        {done ? (
          <div className={styles.successBox}>
            Adgangskoden er nulstillet.
            <button className={styles.saveBtn} onClick={onClose} style={{ marginTop: '1rem' }}>
              Luk
            </button>
          </div>
        ) : (
          <form onSubmit={handleSubmit} className={styles.modalForm}>
            <label className={styles.label}>
              Ny adgangskode
              <div className={styles.pwWrap}>
                <input
                  type={showPw ? 'text' : 'password'}
                  className={styles.input}
                  value={password}
                  onChange={e => setPassword(e.target.value)}
                  required minLength={8}
                  autoFocus
                />
                <button type="button" className={styles.togglePw}
                  onClick={() => setShowPw(p => !p)} tabIndex={-1}>
                  {showPw ? 'Skjul' : 'Vis'}
                </button>
              </div>
            </label>

            {errors.length > 0 && (
              <ul className={styles.errorList}>
                {errors.map((e, i) => <li key={i}>{e}</li>)}
              </ul>
            )}

            <div className={styles.modalActions}>
              <button type="submit" className={styles.saveBtn} disabled={saving}>
                {saving ? 'Nulstiller…' : 'Nulstil adgangskode'}
              </button>
              <button type="button" className={styles.cancelBtn} onClick={onClose}>
                Annuller
              </button>
            </div>
          </form>
        )}
      </div>
    </Backdrop>
  )
}

// ── Department create modal ───────────────────────────────────────────────────

function DepartmentModal({ tenantId, onSaved, onClose }: {
  tenantId: string
  onSaved: (d: Department) => void
  onClose: () => void
}) {
  const [name,   setName]   = useState('')
  const [cycle,  setCycle]  = useState<'Monthly' | 'Weekly'>('Monthly')
  const [method, setMethod] = useState<'Daily' | 'WeeklyTimesheet'>('Daily')
  const [saving, setSaving] = useState(false)
  const [error,  setError]  = useState<string | null>(null)

  async function handleSubmit(e: FormEvent) {
    e.preventDefault()
    setSaving(true)
    try {
      const dept = await tenantUsersApi.createDepartment(tenantId, {
        name, approvalCycle: cycle, entryMethod: method,
      })
      onSaved(dept)
    } catch (err: any) {
      setError(err.message)
    } finally {
      setSaving(false)
    }
  }

  return (
    <Backdrop onClose={onClose}>
      <div className={styles.modal}>
        <h2 className={styles.modalTitle}>Opret afdeling</h2>

        <form onSubmit={handleSubmit} className={styles.modalForm}>
          <label className={styles.label}>
            Afdelingsnavn
            <input className={styles.input} value={name}
              onChange={e => setName(e.target.value)} required autoFocus />
          </label>

          <label className={styles.label}>
            Godkendelsescyklus
            <select className={styles.input} value={cycle}
              onChange={e => setCycle(e.target.value as 'Monthly' | 'Weekly')}>
              <option value="Monthly">Månedlig</option>
              <option value="Weekly">Ugentlig</option>
            </select>
          </label>

          <label className={styles.label}>
            Registreringsmetode
            <select className={styles.input} value={method}
              onChange={e => setMethod(e.target.value as 'Daily' | 'WeeklyTimesheet')}>
              <option value="Daily">Daglig</option>
              <option value="WeeklyTimesheet">Ugeskema</option>
            </select>
          </label>

          {error && <p className={styles.errorMsg}>{error}</p>}

          <div className={styles.modalActions}>
            <button type="submit" className={styles.saveBtn} disabled={saving}>
              {saving ? 'Opretter…' : 'Opret afdeling'}
            </button>
            <button type="button" className={styles.cancelBtn} onClick={onClose}>
              Annuller
            </button>
          </div>
        </form>
      </div>
    </Backdrop>
  )
}

// ── Shared ────────────────────────────────────────────────────────────────────

function Backdrop({ children, onClose }: { children: React.ReactNode; onClose: () => void }) {
  return (
    <div className={styles.backdrop} onClick={e => { if (e.target === e.currentTarget) onClose() }}>
      {children}
    </div>
  )
}

function RoleBadge({ role }: { role: UserRole }) {
  const cls = {
    Employee:   styles.roleEmployee,
    Manager:    styles.roleManager,
    TenantAdmin:styles.roleTenantAdmin,
    SuperAdmin: styles.roleSuperAdmin,
  }[role]
  return <span className={`${styles.roleBadge} ${cls}`}>{ALL_ROLE_LABELS[role]}</span>
}
