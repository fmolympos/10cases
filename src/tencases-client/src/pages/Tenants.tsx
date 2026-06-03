import { FormEvent, useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { tenantsApi, type TenantSummary } from '../api/tenants'
import { useAuth, PLATFORM_AGREEMENT_NUMBER } from '../context/AuthContext'
import styles from './Tenants.module.css'

export default function Tenants() {
  const navigate = useNavigate()
  const { switchTenant, isPlatformTenant } = useAuth()
  const [tenants, setTenants]       = useState<TenantSummary[]>([])
  const [loading, setLoading]       = useState(true)
  const [error, setError]           = useState<string | null>(null)
  const [showForm, setShowForm]     = useState(false)
  const [switching, setSwitching]   = useState<string | null>(null)

  useEffect(() => { loadTenants() }, [])

  async function loadTenants() {
    setLoading(true)
    setError(null)
    try {
      setTenants(await tenantsApi.list())
    } catch (e: any) {
      setError(e.message)
    } finally {
      setLoading(false)
    }
  }

  async function handleToggle(id: string) {
    try {
      const { isActive } = await tenantsApi.toggleActive(id)
      setTenants(prev => prev.map(t => t.id === id ? { ...t, isActive } : t))
    } catch (e: any) {
      setError(e.message)
    }
  }

  async function handleSwitch(t: TenantSummary) {
    setSwitching(t.id)
    try {
      await switchTenant(t.id, t.name)
      navigate('/time-entry')
    } catch (e: any) {
      setError(e.message)
      setSwitching(null)
    }
  }

  return (
    <div className={styles.page}>
      <div className={styles.topBar}>
        <h1 className={styles.title}>Tenants</h1>
        <button className={styles.newBtn} onClick={() => setShowForm(true)}>
          + Ny tenant
        </button>
      </div>

      {error && <p className={styles.error}>{error}</p>}

      {showForm && (
        <CreateTenantForm
          onCreated={t => { setTenants(prev => [t, ...prev]); setShowForm(false) }}
          onCancel={() => setShowForm(false)}
        />
      )}

      {loading
        ? <p className={styles.status}>Henter tenants…</p>
        : (
          <div className={styles.tableWrap}>
            <table className={styles.table}>
              <thead>
                <tr>
                  <th>Aftalenr.</th>
                  <th>Navn</th>
                  <th>Slug</th>
                  <th>Oprettet</th>
                  <th>Status</th>
                  <th></th>
                  <th></th>
                  <th></th>
                </tr>
              </thead>
              <tbody>
                {tenants.length === 0 && (
                  <tr>
                    <td colSpan={7} className={styles.empty}>Ingen tenants endnu</td>
                  </tr>
                )}
                {tenants.map(t => (
                  <tr key={t.id} className={!t.isActive ? styles.inactive : ''}>
                    <td className={styles.agreementNumber}>{t.agreementNumber}</td>
                    <td className={styles.tenantName}>{t.name}</td>
                    <td className={styles.slug}>{t.slug}</td>
                    <td className={styles.muted}>{fmtDate(t.createdAt)}</td>
                    <td>
                      {t.isActive
                        ? <span className={styles.badgeActive}>Aktiv</span>
                        : <span className={styles.badgeSuspended}>Suspenderet</span>}
                    </td>
                    <td>
                      <button
                        className={t.isActive ? styles.suspendBtn : styles.activateBtn}
                        onClick={() => handleToggle(t.id)}
                      >
                        {t.isActive ? 'Suspender' : 'Genaktiver'}
                      </button>
                    </td>
                    <td>
                      <button
                        className={styles.usersBtn}
                        onClick={() => navigate(`/tenants/${t.id}/users`)}
                      >
                        Brugere →
                      </button>
                    </td>
                    <td>
                      <button
                        className={styles.switchBtn}
                        disabled={
                          !t.isActive ||
                          switching === t.id ||
                          // Can't switch to platform when already in platform
                          (isPlatformTenant && t.agreementNumber === PLATFORM_AGREEMENT_NUMBER)
                        }
                        title={
                          isPlatformTenant && t.agreementNumber === PLATFORM_AGREEMENT_NUMBER
                            ? 'Already in this tenant'
                            : undefined
                        }
                        onClick={() => handleSwitch(t)}
                      >
                        {switching === t.id ? '…' : 'Skift til →'}
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
    </div>
  )
}

// ── Create tenant form ────────────────────────────────────────────────────────

function CreateTenantForm({
  onCreated,
  onCancel,
}: {
  onCreated: (t: TenantSummary) => void
  onCancel: () => void
}) {
  const [companyName,    setCompanyName]    = useState('')
  const [adminName,      setAdminName]      = useState('')
  const [adminEmail,     setAdminEmail]     = useState('')
  const [adminPassword,  setAdminPassword]  = useState('')
  const [showPassword,   setShowPassword]   = useState(false)
  const [saving,  setSaving]  = useState(false)
  const [error,   setError]   = useState<string | null>(null)
  const [pwErrors, setPwErrors] = useState<string[]>([])

  async function handleSubmit(e: FormEvent) {
    e.preventDefault()
    setError(null)
    setPwErrors([])
    setSaving(true)
    try {
      const tenant = await tenantsApi.create({ companyName, adminName, adminEmail, adminPassword })
      onCreated(tenant)
    } catch (e: any) {
      // Identity returns { errors: [...] } for password violations
      if (e.data?.errors) setPwErrors(e.data.errors as string[])
      else setError(e.message)
    } finally {
      setSaving(false)
    }
  }

  // Preview the slug as the user types
  const slugPreview = companyName.toLowerCase().replace(/\s+/g, '-').replace(/'/g, '')

  return (
    <div className={styles.formCard}>
      <h2 className={styles.formTitle}>Opret ny tenant</h2>

      <form onSubmit={handleSubmit} className={styles.form}>
        <fieldset className={styles.fieldset}>
          <legend>Virksomhed</legend>
          <label className={styles.label}>
            Firmanavn
            <input
              className={styles.input}
              value={companyName}
              onChange={e => setCompanyName(e.target.value)}
              required
              autoFocus
              placeholder="Acme A/S"
            />
            {companyName && (
              <span className={styles.slugPreview}>Slug: <code>{slugPreview}</code></span>
            )}
          </label>
        </fieldset>

        <fieldset className={styles.fieldset}>
          <legend>Første administrator</legend>

          <label className={styles.label}>
            Fulde navn
            <input
              className={styles.input}
              value={adminName}
              onChange={e => setAdminName(e.target.value)}
              required
              placeholder="Jane Doe"
            />
          </label>

          <label className={styles.label}>
            Email
            <input
              type="email"
              className={styles.input}
              value={adminEmail}
              onChange={e => setAdminEmail(e.target.value)}
              required
              placeholder="jane@acme.dk"
            />
          </label>

          <label className={styles.label}>
            Adgangskode
            <div className={styles.passwordWrap}>
              <input
                type={showPassword ? 'text' : 'password'}
                className={styles.input}
                value={adminPassword}
                onChange={e => setAdminPassword(e.target.value)}
                required
                minLength={8}
                placeholder="Min. 8 tegn"
              />
              <button
                type="button"
                className={styles.togglePw}
                onClick={() => setShowPassword(p => !p)}
                tabIndex={-1}
              >
                {showPassword ? 'Skjul' : 'Vis'}
              </button>
            </div>
          </label>
        </fieldset>

        {error && <p className={styles.errorMsg}>{error}</p>}
        {pwErrors.length > 0 && (
          <ul className={styles.errorList}>
            {pwErrors.map((e, i) => <li key={i}>{e}</li>)}
          </ul>
        )}

        <div className={styles.formActions}>
          <button type="submit" className={styles.createBtn} disabled={saving}>
            {saving ? 'Opretter…' : 'Opret tenant'}
          </button>
          <button type="button" className={styles.cancelBtn} onClick={onCancel}>
            Annuller
          </button>
        </div>
      </form>
    </div>
  )
}

function fmtDate(iso: string) {
  return new Date(iso).toLocaleDateString('da-DK', {
    day: '2-digit', month: 'short', year: 'numeric',
  })
}
