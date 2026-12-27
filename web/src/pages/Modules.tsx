import { useEffect, useState } from 'react'
import { motion } from 'framer-motion'
import { api, session, type Delivery, type ModuleInfo, type Paged, type Webhook } from '../lib/api'
import { fmtDateTime } from '../lib/format'
import { PageHeader, StatusPill } from '../components/ui'

export function Modules() {
  const [modules, setModules] = useState<ModuleInfo[]>([])
  const [hooks, setHooks] = useState<Webhook[]>([])
  const [deliveries, setDeliveries] = useState<Delivery[]>([])
  const isAdmin = session.user?.role === 'Admin'

  useEffect(() => {
    if (!isAdmin) return
    api<ModuleInfo[]>('/api/modules').then(setModules)
    api<Webhook[]>('/api/modules/webhooks').then(setHooks)
    api<Paged<Delivery>>('/api/modules/webhooks/deliveries?pageSize=12').then((r) => setDeliveries(r.items))
  }, [isAdmin])

  if (!isAdmin) return <div className="panel p-6 text-[13px] muted">Only administrators can manage modules.</div>

  return (
    <div>
      <PageHeader title="Modules" subtitle="Event handlers that react to stock, order and invoice changes" />
      <div className="grid grid-cols-3 gap-3">
        {modules.map((m, i) => (
          <motion.div key={m.key} className="panel p-4" initial={{ opacity: 0, y: 6 }} animate={{ opacity: 1, y: 0 }} transition={{ delay: i * 0.05 }}>
            <div className="flex items-center justify-between">
              <div className="text-[13.5px] font-semibold">{m.name}</div>
              <StatusPill status={m.enabled ? 'Healthy' : 'Draft'} />
            </div>
            <p className="mt-1 text-[12px] muted">{m.description}</p>
          </motion.div>
        ))}
      </div>

      <div className="panel mt-4 overflow-hidden">
        <div className="border-b px-4 py-3 text-[13.5px] font-semibold" style={{ borderColor: 'var(--border)' }}>Webhook subscriptions</div>
        <table className="w-full">
          <thead><tr><th className="th">Name</th><th className="th">Target</th><th className="th">Events</th><th className="th text-right">Deliveries</th><th className="th">Last delivery</th><th className="th">State</th></tr></thead>
          <tbody>
            {hooks.map((h) => (
              <tr key={h.id} className="transition-colors hover:bg-[var(--row-hover)]">
                <td className="td font-medium">{h.name}</td>
                <td className="td font-mono text-[12px] muted">{h.targetUrl}</td>
                <td className="td font-mono text-[12px]">{h.events}</td>
                <td className="td text-right tabular-nums">{h.deliveries}</td>
                <td className="td muted">{h.lastDeliveryAt ? fmtDateTime(h.lastDeliveryAt) : '-'}</td>
                <td className="td"><StatusPill status={h.isActive ? 'Healthy' : 'Draft'} /></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <div className="panel mt-4 overflow-hidden">
        <div className="border-b px-4 py-3 text-[13.5px] font-semibold" style={{ borderColor: 'var(--border)' }}>Recent deliveries</div>
        <table className="w-full">
          <thead><tr><th className="th">When</th><th className="th">Subscription</th><th className="th">Event</th><th className="th">Status</th><th className="th text-right">Response</th></tr></thead>
          <tbody>
            {deliveries.map((d) => (
              <tr key={d.id} className="transition-colors hover:bg-[var(--row-hover)]">
                <td className="td text-[12px] muted">{fmtDateTime(d.createdAt)}</td>
                <td className="td">{d.subscription}</td>
                <td className="td font-mono text-[12px]">{d.eventName}</td>
                <td className="td"><StatusPill status={d.status} /></td>
                <td className="td text-right tabular-nums">{d.responseCode ?? '-'}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  )
}
