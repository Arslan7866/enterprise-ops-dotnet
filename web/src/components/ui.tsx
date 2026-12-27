import { AnimatePresence, motion } from 'framer-motion'
import { ChevronLeft, ChevronRight, X, ArrowDown, ArrowUp, ArrowUpDown } from 'lucide-react'
import { useEffect, useRef, useState, type ReactNode } from 'react'

export function StatusPill({ status }: { status: string }) {
  const tone: Record<string, string> = {
    Healthy: 'emerald', Paid: 'emerald', Invoiced: 'emerald', Received: 'emerald', Delivered: 'emerald',
    Watch: 'amber', Confirmed: 'amber', Issued: 'amber', Ordered: 'amber', Simulated: 'sky',
    Low: 'amber', Draft: 'zinc',
    OutOfStock: 'rose', Cancelled: 'rose', Void: 'rose', Failed: 'rose', Overdue: 'rose',
    Dispatched: 'sky',
  }
  const t = tone[status] ?? 'zinc'
  const cls: Record<string, string> = {
    emerald: 'bg-emerald-50 text-emerald-700 ring-emerald-600/20 dark:bg-emerald-500/10 dark:text-emerald-400 dark:ring-emerald-400/20',
    amber: 'bg-amber-50 text-amber-700 ring-amber-600/20 dark:bg-amber-500/10 dark:text-amber-400 dark:ring-amber-400/20',
    rose: 'bg-rose-50 text-rose-700 ring-rose-600/20 dark:bg-rose-500/10 dark:text-rose-400 dark:ring-rose-400/20',
    sky: 'bg-sky-50 text-sky-700 ring-sky-600/20 dark:bg-sky-500/10 dark:text-sky-400 dark:ring-sky-400/20',
    zinc: 'bg-zinc-100 text-zinc-600 ring-zinc-500/20 dark:bg-zinc-500/10 dark:text-zinc-400 dark:ring-zinc-400/20',
  }
  const label = status === 'OutOfStock' ? 'Out of stock' : status
  return (
    <span className={`inline-flex items-center gap-1.5 rounded-full px-2 py-0.5 text-[11px] font-medium ring-1 ring-inset ${cls[t]}`}>
      <span className="h-1.5 w-1.5 rounded-full bg-current opacity-70" />
      {label}
    </span>
  )
}

export function AnimatedNumber({ value, format, duration = 900 }: { value: number; format: (v: number) => string; duration?: number }) {
  const [display, setDisplay] = useState(0)
  const from = useRef(0)

  useEffect(() => {
    const start = performance.now()
    const origin = from.current
    let frame = 0
    const tick = (now: number) => {
      const t = Math.min(1, (now - start) / duration)
      const eased = 1 - Math.pow(1 - t, 3)
      const current = origin + (value - origin) * eased
      setDisplay(current)
      if (t < 1) frame = requestAnimationFrame(tick)
      else from.current = value
    }
    frame = requestAnimationFrame(tick)
    return () => cancelAnimationFrame(frame)
  }, [value, duration])

  return <span className="tabular-nums">{format(display)}</span>
}

export function PageHeader({ title, subtitle, actions }: { title: string; subtitle?: string; actions?: ReactNode }) {
  return (
    <div className="mb-5 flex flex-wrap items-end justify-between gap-3">
      <div>
        <h1 className="text-[20px] font-semibold tracking-tight">{title}</h1>
        {subtitle && <p className="mt-0.5 text-[13px] muted">{subtitle}</p>}
      </div>
      {actions && <div className="flex items-center gap-2">{actions}</div>}
    </div>
  )
}

export function SortHeader({ label, field, sort, desc, onSort, align = 'left' }: {
  label: string
  field: string
  sort: string
  desc: boolean
  onSort: (field: string) => void
  align?: 'left' | 'right'
}) {
  const active = sort === field
  const Icon = !active ? ArrowUpDown : desc ? ArrowDown : ArrowUp
  return (
    <th className={`th ${align === 'right' ? 'text-right' : ''}`}>
      <button
        type="button"
        onClick={() => onSort(field)}
        className={`group inline-flex items-center gap-1 uppercase tracking-[0.04em] transition-colors hover:text-[var(--text)] ${active ? 'text-[var(--text)]' : ''}`}
      >
        {label}
        <Icon size={12} className={`transition-opacity ${active ? 'opacity-100' : 'opacity-0 group-hover:opacity-60'}`} />
      </button>
    </th>
  )
}

export function Pagination({ page, pageSize, total, onPage }: { page: number; pageSize: number; total: number; onPage: (p: number) => void }) {
  const pages = Math.max(1, Math.ceil(total / pageSize))
  const from = total === 0 ? 0 : (page - 1) * pageSize + 1
  const to = Math.min(total, page * pageSize)
  return (
    <div className="flex items-center justify-between border-t px-3 py-2 text-[12px] muted" style={{ borderColor: 'var(--border)' }}>
      <span>{from}-{to} of {total}</span>
      <div className="flex items-center gap-1">
        <button className="btn h-7 px-2" disabled={page <= 1} onClick={() => onPage(page - 1)} aria-label="Previous page"><ChevronLeft size={14} /></button>
        <span className="px-2 tabular-nums">{page} / {pages}</span>
        <button className="btn h-7 px-2" disabled={page >= pages} onClick={() => onPage(page + 1)} aria-label="Next page"><ChevronRight size={14} /></button>
      </div>
    </div>
  )
}

export function Drawer({ open, onClose, title, subtitle, children, footer, width = 520 }: {
  open: boolean
  onClose: () => void
  title: ReactNode
  subtitle?: ReactNode
  children: ReactNode
  footer?: ReactNode
  width?: number
}) {
  useEffect(() => {
    if (!open) return
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [open, onClose])

  return (
    <AnimatePresence>
      {open && (
        <>
          <motion.div
            className="fixed inset-0 z-40 bg-zinc-950/30 backdrop-blur-[1px]"
            initial={{ opacity: 0 }} animate={{ opacity: 1 }} exit={{ opacity: 0 }}
            transition={{ duration: 0.18 }}
            onClick={onClose}
          />
          <motion.aside
            className="fixed right-0 top-0 z-50 flex h-full flex-col border-l shadow-2xl"
            style={{ width, maxWidth: '100vw', background: 'var(--surface)', borderColor: 'var(--border)' }}
            initial={{ x: '100%' }} animate={{ x: 0 }} exit={{ x: '100%' }}
            transition={{ type: 'spring', stiffness: 380, damping: 38 }}
          >
            <header className="flex items-start justify-between border-b px-5 py-4" style={{ borderColor: 'var(--border)' }}>
              <div>
                <div className="text-[15px] font-semibold">{title}</div>
                {subtitle && <div className="mt-0.5 text-[12px] muted">{subtitle}</div>}
              </div>
              <button className="btn h-7 w-7 px-0" onClick={onClose} aria-label="Close"><X size={14} /></button>
            </header>
            <div className="flex-1 overflow-y-auto px-5 py-4">{children}</div>
            {footer && <footer className="flex justify-end gap-2 border-t px-5 py-3" style={{ borderColor: 'var(--border)' }}>{footer}</footer>}
          </motion.aside>
        </>
      )}
    </AnimatePresence>
  )
}

export function Modal({ open, onClose, title, children, footer }: {
  open: boolean
  onClose: () => void
  title: string
  children: ReactNode
  footer?: ReactNode
}) {
  useEffect(() => {
    if (!open) return
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [open, onClose])

  return (
    <AnimatePresence>
      {open && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4">
          <motion.div className="absolute inset-0 bg-zinc-950/35" initial={{ opacity: 0 }} animate={{ opacity: 1 }} exit={{ opacity: 0 }} onClick={onClose} />
          <motion.div
            role="dialog"
            className="panel relative w-full max-w-md shadow-xl"
            initial={{ opacity: 0, scale: 0.96, y: 8 }}
            animate={{ opacity: 1, scale: 1, y: 0 }}
            exit={{ opacity: 0, scale: 0.97, y: 6 }}
            transition={{ duration: 0.18, ease: [0.2, 0.8, 0.2, 1] }}
          >
            <header className="flex items-center justify-between border-b px-5 py-3.5" style={{ borderColor: 'var(--border)' }}>
              <div className="text-[14px] font-semibold">{title}</div>
              <button className="btn h-7 w-7 px-0" onClick={onClose} aria-label="Close"><X size={14} /></button>
            </header>
            <div className="px-5 py-4">{children}</div>
            {footer && <footer className="flex justify-end gap-2 border-t px-5 py-3" style={{ borderColor: 'var(--border)' }}>{footer}</footer>}
          </motion.div>
        </div>
      )}
    </AnimatePresence>
  )
}

export function Tabs<T extends string>({ tabs, value, onChange }: { tabs: { key: T; label: string; count?: number }[]; value: T; onChange: (v: T) => void }) {
  return (
    <div className="flex items-center gap-1 border-b" style={{ borderColor: 'var(--border)' }}>
      {tabs.map((t) => {
        const active = t.key === value
        return (
          <button
            key={t.key}
            onClick={() => onChange(t.key)}
            className={`relative px-3 py-2 text-[13px] font-medium transition-colors ${active ? 'text-[var(--text)]' : 'muted hover:text-[var(--text)]'}`}
          >
            {t.label}
            {t.count !== undefined && <span className="ml-1.5 rounded bg-zinc-100 px-1.5 py-0.5 text-[11px] tabular-nums dark:bg-zinc-800">{t.count}</span>}
            {active && <motion.span layoutId="tab-underline" className="absolute inset-x-2 -bottom-px h-0.5 rounded-full bg-[var(--text)]" transition={{ type: 'spring', stiffness: 500, damping: 40 }} />}
          </button>
        )
      })}
    </div>
  )
}

export function Skeleton({ className = '' }: { className?: string }) {
  return <div className={`animate-pulse rounded bg-zinc-200/70 dark:bg-zinc-800 ${className}`} />
}

export function EmptyState({ text }: { text: string }) {
  return <div className="py-12 text-center text-[13px] muted">{text}</div>
}

export function Toast({ message, tone = 'ok', onDone }: { message: string | null; tone?: 'ok' | 'error'; onDone: () => void }) {
  useEffect(() => {
    if (!message) return
    const id = setTimeout(onDone, 3200)
    return () => clearTimeout(id)
  }, [message, onDone])

  return (
    <AnimatePresence>
      {message && (
        <motion.div
          className="fixed bottom-5 left-1/2 z-[60] -translate-x-1/2 rounded-lg border px-4 py-2 text-[13px] shadow-lg"
          style={{ background: 'var(--surface)', borderColor: 'var(--border)' }}
          initial={{ opacity: 0, y: 12 }} animate={{ opacity: 1, y: 0 }} exit={{ opacity: 0, y: 8 }}
        >
          <span className={tone === 'error' ? 'text-rose-600 dark:text-rose-400' : ''}>{message}</span>
        </motion.div>
      )}
    </AnimatePresence>
  )
}
