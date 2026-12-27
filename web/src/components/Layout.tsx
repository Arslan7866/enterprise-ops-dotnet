import { NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom'
import { AnimatePresence, motion } from 'framer-motion'
import { LayoutDashboard, Boxes, ClipboardList, Users, Puzzle, LogOut, Moon, Sun, Search, Bell } from 'lucide-react'
import { useEffect, useState } from 'react'
import { logout, session } from '../lib/api'

const nav = [
  { to: '/', label: 'Dashboard', icon: LayoutDashboard, end: true },
  { to: '/inventory', label: 'Inventory', icon: Boxes },
  { to: '/orders', label: 'Orders & Invoices', icon: ClipboardList },
  { to: '/customers', label: 'Customers', icon: Users },
  { to: '/modules', label: 'Modules', icon: Puzzle, adminOnly: true },
]

export function Layout() {
  const user = session.user
  const location = useLocation()
  const navigate = useNavigate()
  const [dark, setDark] = useState(() => document.documentElement.classList.contains('dark'))

  useEffect(() => {
    if (!session.access) navigate('/login', { replace: true })
  }, [navigate])

  const toggleTheme = () => {
    const next = !dark
    setDark(next)
    document.documentElement.classList.toggle('dark', next)
    localStorage.setItem('ops.theme', next ? 'dark' : 'light')
  }

  const initials = (user?.displayName ?? '?').split(' ').map((p) => p[0]).slice(0, 2).join('')

  return (
    <div className="flex h-full">
      <aside className="flex w-[232px] shrink-0 flex-col border-r" style={{ background: 'var(--surface)', borderColor: 'var(--border)' }}>
        <div className="flex h-14 items-center gap-2.5 border-b px-4" style={{ borderColor: 'var(--border)' }}>
          <div className="flex h-7 w-7 items-center justify-center rounded-md bg-[var(--accent)] text-[var(--accent-fg)]">
            <svg width="15" height="15" viewBox="0 0 32 32" fill="currentColor"><path d="M9 21V11h4v10zm5 0v-6h4v6zm5 0V8h4v13z" /></svg>
          </div>
          <div className="leading-tight">
            <div className="text-[13px] font-semibold">Enterprise Ops</div>
            <div className="text-[11px] muted">{user?.tenantName ?? ''}</div>
          </div>
        </div>

        <nav className="flex-1 space-y-0.5 p-2">
          <div className="px-2 pb-1 pt-2 text-[10px] font-medium uppercase tracking-wider muted">Workspace</div>
          {nav.filter((n) => !n.adminOnly || user?.role === 'Admin').map((n) => (
            <NavLink
              key={n.to}
              to={n.to}
              end={n.end}
              className={({ isActive }) =>
                `relative flex items-center gap-2.5 rounded-md px-2.5 py-1.5 text-[13px] transition-colors ${isActive ? 'font-medium text-[var(--text)]' : 'muted hover:bg-[var(--row-hover)] hover:text-[var(--text)]'}`
              }
            >
              {({ isActive }) => (
                <>
                  {isActive && (
                    <motion.span layoutId="nav-active" className="absolute inset-0 rounded-md bg-[var(--row-hover)]" transition={{ type: 'spring', stiffness: 500, damping: 40 }} />
                  )}
                  <n.icon size={15} className="relative" />
                  <span className="relative">{n.label}</span>
                </>
              )}
            </NavLink>
          ))}
        </nav>

        <div className="border-t p-3" style={{ borderColor: 'var(--border)' }}>
          <div className="flex items-center gap-2.5">
            <div className="flex h-8 w-8 items-center justify-center rounded-full bg-zinc-200 text-[11px] font-semibold dark:bg-zinc-700">{initials}</div>
            <div className="min-w-0 flex-1 leading-tight">
              <div className="truncate text-[12.5px] font-medium">{user?.displayName}</div>
              <div className="text-[11px] muted">{user?.role === 'OpsManager' ? 'Ops Manager' : user?.role === 'WarehouseStaff' ? 'Warehouse Staff' : user?.role}</div>
            </div>
            <button
              className="btn h-7 w-7 px-0"
              title="Sign out"
              onClick={async () => { await logout(); navigate('/login') }}
            >
              <LogOut size={13} />
            </button>
          </div>
        </div>
      </aside>

      <div className="flex min-w-0 flex-1 flex-col">
        <header className="flex h-14 shrink-0 items-center justify-between border-b px-6" style={{ background: 'var(--surface)', borderColor: 'var(--border)' }}>
          <div className="relative w-[320px]">
            <Search size={14} className="pointer-events-none absolute left-2.5 top-1/2 -translate-y-1/2 muted" />
            <input className="input w-full pl-8" placeholder="Search SKU, order or customer" onKeyDown={(e) => {
              if (e.key === 'Enter') {
                const q = (e.target as HTMLInputElement).value.trim()
                if (q) navigate(`/inventory?search=${encodeURIComponent(q)}`)
              }
            }} />
          </div>
          <div className="flex items-center gap-2">
            <span className="hidden items-center gap-1.5 rounded-full border px-2 py-0.5 text-[11px] muted md:inline-flex" style={{ borderColor: 'var(--border)' }}>
              <span className="h-1.5 w-1.5 rounded-full bg-emerald-500" /> API connected
            </span>
            <button className="btn h-8 w-8 px-0" title="Notifications" onClick={() => navigate('/inventory?status=Low')}><Bell size={14} /></button>
            <button className="btn h-8 w-8 px-0" title="Toggle theme" onClick={toggleTheme}>
              <AnimatePresence mode="wait" initial={false}>
                <motion.span key={dark ? 'sun' : 'moon'} initial={{ rotate: -60, opacity: 0 }} animate={{ rotate: 0, opacity: 1 }} exit={{ rotate: 60, opacity: 0 }} transition={{ duration: 0.15 }} className="flex">
                  {dark ? <Sun size={14} /> : <Moon size={14} />}
                </motion.span>
              </AnimatePresence>
            </button>
          </div>
        </header>

        <main className="flex-1 overflow-y-auto">
          <AnimatePresence mode="wait">
            <motion.div
              key={location.pathname}
              className="mx-auto max-w-[1400px] px-6 py-5"
              initial={{ opacity: 0, y: 6 }}
              animate={{ opacity: 1, y: 0 }}
              exit={{ opacity: 0, y: -4 }}
              transition={{ duration: 0.18, ease: 'easeOut' }}
            >
              <Outlet />
            </motion.div>
          </AnimatePresence>
        </main>
      </div>
    </div>
  )
}
