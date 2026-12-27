import { useState, type FormEvent } from 'react'
import { useNavigate } from 'react-router-dom'
import { motion } from 'framer-motion'
import { login } from '../lib/api'

const demoAccounts = [
  { role: 'Admin', email: 'admin@meridian.example', hint: 'Full access, modules and webhooks' },
  { role: 'Ops Manager', email: 'ops@meridian.example', hint: 'Orders, invoices and customers' },
  { role: 'Warehouse Staff', email: 'warehouse@meridian.example', hint: 'Stock adjustments and dispatch' },
]

export function Login() {
  const navigate = useNavigate()
  const [email, setEmail] = useState('admin@meridian.example')
  const [password, setPassword] = useState('Demo123!')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState<string | null>(null)

  const submit = async (e?: FormEvent, demoEmail?: string) => {
    e?.preventDefault()
    const mail = demoEmail ?? email
    setBusy(demoEmail ?? 'form')
    setError(null)
    try {
      await login(mail, demoEmail ? 'Demo123!' : password)
      navigate('/')
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Sign in failed')
    } finally {
      setBusy(null)
    }
  }

  return (
    <div className="flex min-h-full items-center justify-center p-6">
      <motion.div
        className="grid w-full max-w-[860px] overflow-hidden rounded-xl border shadow-sm md:grid-cols-[1fr_340px]"
        style={{ background: 'var(--surface)', borderColor: 'var(--border)' }}
        initial={{ opacity: 0, y: 10 }} animate={{ opacity: 1, y: 0 }} transition={{ duration: 0.25 }}
      >
        <div className="p-8">
          <div className="mb-6 flex items-center gap-2.5">
            <div className="flex h-8 w-8 items-center justify-center rounded-md bg-[var(--accent)] text-[var(--accent-fg)]">
              <svg width="16" height="16" viewBox="0 0 32 32" fill="currentColor"><path d="M9 21V11h4v10zm5 0v-6h4v6zm5 0V8h4v13z" /></svg>
            </div>
            <div>
              <div className="text-[15px] font-semibold">Enterprise Ops</div>
              <div className="text-[12px] muted">Inventory, orders and invoicing</div>
            </div>
          </div>

          <form onSubmit={submit} className="space-y-3">
            <label className="block">
              <span className="mb-1 block text-[12px] font-medium">Email</span>
              <input className="input h-9 w-full" value={email} onChange={(e) => setEmail(e.target.value)} autoComplete="username" />
            </label>
            <label className="block">
              <span className="mb-1 block text-[12px] font-medium">Password</span>
              <input className="input h-9 w-full" type="password" value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="current-password" />
            </label>
            {error && <motion.p initial={{ opacity: 0, x: -4 }} animate={{ opacity: 1, x: 0 }} className="text-[12px] text-rose-600">{error}</motion.p>}
            <button className="btn btn-primary h-9 w-full" disabled={busy !== null}>{busy === 'form' ? 'Signing in...' : 'Sign in'}</button>
          </form>
        </div>

        <div className="border-t p-6 md:border-l md:border-t-0" style={{ background: 'var(--surface-2)', borderColor: 'var(--border)' }}>
          <div className="text-[13px] font-semibold">Demo login</div>
          <p className="mt-1 text-[12px] muted">Pick a role to sign in with the seeded Meridian account.</p>
          <div className="mt-4 space-y-2">
            {demoAccounts.map((a, i) => (
              <motion.button
                key={a.email}
                type="button"
                onClick={() => submit(undefined, a.email)}
                disabled={busy !== null}
                className="w-full rounded-lg border px-3 py-2.5 text-left transition-colors hover:border-zinc-400 hover:bg-[var(--surface)]"
                style={{ borderColor: 'var(--border)', background: 'var(--surface)' }}
                initial={{ opacity: 0, x: 8 }} animate={{ opacity: 1, x: 0 }} transition={{ delay: 0.08 * i + 0.1 }}
                whileHover={{ x: 2 }}
                whileTap={{ scale: 0.99 }}
              >
                <div className="flex items-center justify-between">
                  <span className="text-[13px] font-medium">{a.role}</span>
                  <span className="text-[11px] muted">{busy === a.email ? 'Signing in...' : 'Use'}</span>
                </div>
                <div className="mt-0.5 text-[11.5px] muted">{a.hint}</div>
              </motion.button>
            ))}
          </div>
          <p className="mt-4 text-[11px] muted">Password for all demo users: Demo123!</p>
        </div>
      </motion.div>
    </div>
  )
}
