import { FormEvent, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { type TenantOption } from '../api/auth'
import { useAuth } from '../context/AuthContext'
import styles from './Login.module.css'

const ROLE_LABELS: Record<string, string> = {
  Employee:   'Employee',
  Manager:    'Manager',
  TenantAdmin:'Tenant Admin',
  SuperAdmin: 'Super Admin',
}

export default function Login() {
  const { login, selectTenant } = useAuth()
  const navigate = useNavigate()

  const [email,    setEmail]    = useState('')
  const [password, setPassword] = useState('')
  const [error,    setError]    = useState<string | null>(null)
  const [loading,  setLoading]  = useState(false)

  // Multi-tenant picker state
  const [tenants,       setTenants]       = useState<TenantOption[] | null>(null)
  const [pickingTenant, setPickingTenant] = useState(false)

  async function handleSubmit(e: FormEvent) {
    e.preventDefault()
    setError(null)
    setLoading(true)
    try {
      const options = await login(email, password)
      if (options) {
        // Multiple tenants — show picker
        setTenants(options)
      } else {
        navigate('/')
      }
    } catch (err: any) {
      setError(err.message ?? 'Login failed')
    } finally {
      setLoading(false)
    }
  }

  async function handlePickTenant(agreementNumber: number) {
    setError(null)
    setPickingTenant(true)
    try {
      await selectTenant(email, password, agreementNumber)
      navigate('/')
    } catch (err: any) {
      setError(err.message ?? 'Login failed')
      setTenants(null)
    } finally {
      setPickingTenant(false)
    }
  }

  // ── Tenant picker ─────────────────────────────────────────────────────────

  if (tenants) {
    return (
      <div className={styles.page}>
        <div className={styles.card}>
          <h1 className={styles.title}>Select workspace</h1>
          <p className={styles.subtitle}>
            <strong>{email}</strong> has access to multiple tenants.
            Choose which one to sign in to.
          </p>

          {error && <p className={styles.error}>{error}</p>}

          <div className={styles.tenantList}>
            {tenants.map(t => (
              <button
                key={t.agreementNumber}
                className={styles.tenantBtn}
                disabled={pickingTenant}
                onClick={() => handlePickTenant(t.agreementNumber)}
              >
                <span className={styles.tenantName}>{t.name}</span>
                <span className={styles.tenantMeta}>
                  #{t.agreementNumber} · {ROLE_LABELS[t.role] ?? t.role}
                </span>
              </button>
            ))}
          </div>

          <button
            className={styles.backLink}
            onClick={() => { setTenants(null); setError(null) }}
          >
            ← Back
          </button>
        </div>
      </div>
    )
  }

  // ── Login form ────────────────────────────────────────────────────────────

  return (
    <div className={styles.page}>
      <div className={styles.card}>
        <h1 className={styles.title}>10Cases</h1>
        <p className={styles.subtitle}>Sign in to continue</p>

        <form onSubmit={handleSubmit} className={styles.form}>
          <label className={styles.label}>
            Email
            <input
              type="email"
              className={styles.input}
              value={email}
              onChange={e => setEmail(e.target.value)}
              required
              autoFocus
            />
          </label>

          <label className={styles.label}>
            Password
            <input
              type="password"
              className={styles.input}
              value={password}
              onChange={e => setPassword(e.target.value)}
              required
            />
          </label>

          {error && <p className={styles.error}>{error}</p>}

          <button type="submit" className={styles.btn} disabled={loading}>
            {loading ? 'Signing in…' : 'Sign in'}
          </button>
        </form>
      </div>
    </div>
  )
}
