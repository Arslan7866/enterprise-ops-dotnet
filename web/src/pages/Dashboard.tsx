import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { motion } from 'framer-motion'
import { Area, Bar, CartesianGrid, ComposedChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { ArrowDownRight, ArrowUpRight, Download } from 'lucide-react'
import { api, type Dashboard as DashboardData } from '../lib/api'
import { fmtCompact, fmtMoney, fmtNum, timeAgo } from '../lib/format'
import { AnimatedNumber, PageHeader, Skeleton, StatusPill } from '../components/ui'

const cardMotion = {
  hidden: { opacity: 0, y: 8 },
  show: (i: number) => ({ opacity: 1, y: 0, transition: { delay: i * 0.05, duration: 0.25 } }),
}

function Kpi({ i, label, value, format, hint, delta }: { i: number; label: string; value: number; format: (v: number) => string; hint?: string; delta?: number }) {
  return (
    <motion.div className="panel p-4 transition-shadow hover:shadow-sm" variants={cardMotion} custom={i} initial="hidden" animate="show" whileHover={{ y: -1 }}>
      <div className="text-[12px] muted">{label}</div>
      <div className="mt-1.5 text-[22px] font-semibold tracking-tight"><AnimatedNumber value={value} format={format} /></div>
      <div className="mt-1 flex items-center gap-1 text-[11.5px] muted">
        {delta !== undefined && (
          <span className={`inline-flex items-center gap-0.5 font-medium ${delta >= 0 ? 'text-emerald-600 dark:text-emerald-400' : 'text-rose-600 dark:text-rose-400'}`}>
            {delta >= 0 ? <ArrowUpRight size={12} /> : <ArrowDownRight size={12} />}
            {Math.abs(delta).toFixed(1)}%
          </span>
        )}
        {hint}
      </div>
    </motion.div>
  )
}

export function Dashboard() {
  const [data, setData] = useState<DashboardData | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    api<DashboardData>('/api/analytics/dashboard').then(setData).catch((e) => setError(e.message))
  }, [])

  if (error) return <div className="panel p-6 text-[13px] text-rose-600">{error}</div>
  if (!data) {
    return (
      <div className="space-y-4">
        <Skeleton className="h-8 w-64" />
        <div className="grid grid-cols-4 gap-4">{[0, 1, 2, 3].map((i) => <Skeleton key={i} className="h-24" />)}</div>
        <Skeleton className="h-72" />
      </div>
    )
  }

  const k = data.kpis
  const axisColor = 'var(--muted)'

  return (
    <div>
      <PageHeader
        title="Operations overview"
        subtitle="Revenue, order flow and stock health across all warehouses"
        actions={<button className="btn"><Download size={13} /> Export</button>}
      />

      <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
        <Kpi i={0} label="Revenue this month" value={k.revenueThisMonth} format={fmtMoney} delta={k.revenueChangePct} hint={`vs ${fmtMoney(k.revenueLastMonth)} last month`} />
        <Kpi i={1} label="Orders this month" value={k.ordersThisMonth} format={(v) => fmtNum(Math.round(v))} hint={`${k.ordersLastMonth} last month`} />
        <Kpi i={2} label="Open order value" value={k.openOrderValue} format={fmtMoney} hint="Draft and confirmed orders" />
        <Kpi i={3} label="Outstanding receivables" value={k.outstandingReceivables} format={fmtMoney} hint={`${fmtMoney(k.overdueReceivables)} overdue`} />
      </div>

      <div className="mt-4 grid grid-cols-1 gap-4 xl:grid-cols-3">
        <motion.div className="panel p-4 xl:col-span-2" variants={cardMotion} custom={4} initial="hidden" animate="show">
          <div className="mb-3 flex items-center justify-between">
            <div>
              <div className="text-[13.5px] font-semibold">Revenue and order volume</div>
              <div className="text-[11.5px] muted">Trailing 12 months, invoiced revenue</div>
            </div>
            <div className="flex items-center gap-3 text-[11.5px] muted">
              <span className="flex items-center gap-1.5"><span className="h-2 w-2 rounded-sm bg-zinc-800 dark:bg-zinc-200" /> Revenue</span>
              <span className="flex items-center gap-1.5"><span className="h-2 w-2 rounded-sm bg-zinc-300 dark:bg-zinc-600" /> Orders</span>
            </div>
          </div>
          <div className="h-[260px]">
            <ResponsiveContainer>
              <ComposedChart data={data.monthly} margin={{ top: 8, right: 4, left: -8, bottom: 0 }}>
                <defs>
                  <linearGradient id="rev" x1="0" y1="0" x2="0" y2="1">
                    <stop offset="0%" stopColor="#52525b" stopOpacity={0.22} />
                    <stop offset="100%" stopColor="#52525b" stopOpacity={0.02} />
                  </linearGradient>
                </defs>
                <CartesianGrid vertical={false} stroke="var(--border)" />
                <XAxis dataKey="month" tick={{ fontSize: 11, fill: axisColor }} axisLine={false} tickLine={false} />
                <YAxis yAxisId="rev" tick={{ fontSize: 11, fill: axisColor }} axisLine={false} tickLine={false} tickFormatter={(v) => fmtCompact(Number(v))} />
                <YAxis yAxisId="ord" orientation="right" tick={{ fontSize: 11, fill: axisColor }} axisLine={false} tickLine={false} />
                <Tooltip
                  cursor={{ stroke: 'var(--border-strong)', strokeDasharray: 3 }}
                  contentStyle={{ background: 'var(--surface)', border: '1px solid var(--border)', borderRadius: 8, fontSize: 12, color: 'var(--text)' }}
                  formatter={(value, name) => (name === 'revenue' ? [fmtMoney(Number(value)), 'Revenue'] : [String(value), 'Orders'])}
                />
                <Bar yAxisId="ord" dataKey="orders" fill="#d4d4d8" radius={[3, 3, 0, 0]} barSize={18} animationDuration={900} />
                <Area yAxisId="rev" type="monotone" dataKey="revenue" stroke="#3f3f46" strokeWidth={2} fill="url(#rev)" animationDuration={1100} dot={false} activeDot={{ r: 4 }} />
              </ComposedChart>
            </ResponsiveContainer>
          </div>
        </motion.div>

        <motion.div className="panel p-4" variants={cardMotion} custom={5} initial="hidden" animate="show">
          <div className="text-[13.5px] font-semibold">Warehouse utilisation</div>
          <div className="text-[11.5px] muted">Units on hand against capacity</div>
          <div className="mt-4 space-y-4">
            {data.warehouses.map((wh, i) => (
              <div key={wh.code}>
                <div className="flex items-baseline justify-between text-[12.5px]">
                  <span className="font-medium">{wh.name} <span className="ml-1 font-mono text-[11px] muted">{wh.code}</span></span>
                  <span className="tabular-nums">{wh.utilization.toFixed(1)}%</span>
                </div>
                <div className="mt-1.5 h-2 overflow-hidden rounded-full bg-zinc-100 dark:bg-zinc-800">
                  <motion.div
                    className={`h-full rounded-full ${wh.utilization > 85 ? 'bg-amber-500' : 'bg-zinc-700 dark:bg-zinc-300'}`}
                    initial={{ width: 0 }} animate={{ width: `${Math.min(100, wh.utilization)}%` }}
                    transition={{ duration: 0.9, delay: 0.2 + i * 0.1, ease: 'easeOut' }}
                  />
                </div>
                <div className="mt-1 flex justify-between text-[11px] muted">
                  <span>{fmtNum(wh.onHandUnits)} / {fmtNum(wh.capacityUnits)} units</span>
                  <span>{fmtMoney(wh.stockValue)}</span>
                </div>
              </div>
            ))}
          </div>

          <div className="mt-5 border-t pt-4" style={{ borderColor: 'var(--border)' }}>
            <div className="mb-2 text-[12px] font-medium">Order pipeline</div>
            <div className="grid grid-cols-5 gap-1.5">
              {data.pipeline.map((p) => (
                <div key={p.status} className="rounded-md border px-1.5 py-1.5 text-center transition-colors hover:bg-[var(--row-hover)]" style={{ borderColor: 'var(--border)' }}>
                  <div className="text-[15px] font-semibold tabular-nums"><AnimatedNumber value={p.count} format={(v) => String(Math.round(v))} /></div>
                  <div className="text-[10px] muted">{p.status}</div>
                </div>
              ))}
            </div>
          </div>
        </motion.div>
      </div>

      <div className="mt-4 grid grid-cols-1 gap-4 xl:grid-cols-3">
        <motion.div className="panel overflow-hidden xl:col-span-2" variants={cardMotion} custom={6} initial="hidden" animate="show">
          <div className="flex items-center justify-between border-b px-4 py-3" style={{ borderColor: 'var(--border)' }}>
            <div>
              <div className="text-[13.5px] font-semibold">Low stock, reorder needed</div>
              <div className="text-[11.5px] muted">{k.lowStockCount} stock lines at or below reorder point</div>
            </div>
            <Link to="/inventory?status=Low" className="btn h-7 text-[12px]">View all</Link>
          </div>
          <table className="w-full">
            <thead>
              <tr>
                <th className="th px-2.5">SKU</th>
                <th className="th px-2.5">Item</th>
                <th className="th px-2.5">Warehouse</th>
                <th className="th px-2.5 text-right">Available</th>
                <th className="th px-2.5 text-right">Reorder pt</th>
                <th className="th px-2.5 text-right">Reorder qty</th>
              </tr>
            </thead>
            <tbody>
              {data.lowStock.map((r, i) => (
                <motion.tr key={r.balanceId} className="transition-colors hover:bg-[var(--row-hover)]" initial={{ opacity: 0 }} animate={{ opacity: 1 }} transition={{ delay: 0.3 + i * 0.04 }}>
                  <td className="td px-2.5 font-mono text-[12px]">{r.sku}</td>
                  <td className="td px-2.5">{r.productName}</td>
                  <td className="td px-2.5 font-mono text-[12px]">{r.warehouseCode}</td>
                  <td className="td px-2.5 text-right tabular-nums">
                    <span className={r.available <= 0 ? 'font-medium text-rose-600 dark:text-rose-400' : 'font-medium text-amber-600 dark:text-amber-400'}>{fmtNum(r.available)}</span>
                  </td>
                  <td className="td px-2.5 text-right tabular-nums muted">{fmtNum(r.reorderPoint)}</td>
                  <td className="td px-2.5 text-right tabular-nums">{fmtNum(r.suggestedReorder)}</td>
                </motion.tr>
              ))}
            </tbody>
          </table>
        </motion.div>

        <motion.div className="panel" variants={cardMotion} custom={7} initial="hidden" animate="show">
          <div className="border-b px-4 py-3" style={{ borderColor: 'var(--border)' }}>
            <div className="text-[13.5px] font-semibold">Recent activity</div>
            <div className="text-[11.5px] muted">From the audit log</div>
          </div>
          <ul className="divide-y" style={{ borderColor: 'var(--border)' }}>
            {data.activity.slice(0, 8).map((a, i) => (
              <motion.li key={i} className="flex gap-3 px-4 py-2.5 transition-colors hover:bg-[var(--row-hover)]" style={{ borderColor: 'var(--border)' }} initial={{ opacity: 0, x: 6 }} animate={{ opacity: 1, x: 0 }} transition={{ delay: 0.3 + i * 0.04 }}>
                <div className="mt-1.5 h-1.5 w-1.5 shrink-0 rounded-full bg-zinc-400" />
                <div className="min-w-0 flex-1">
                  <div className="flex items-center justify-between gap-2">
                    <span className="truncate text-[12.5px]"><span className="font-medium">{a.actor}</span> <span className="font-mono text-[11.5px] muted">{a.entityRef}</span></span>
                    <span className="shrink-0 text-[11px] muted">{timeAgo(a.createdAt)}</span>
                  </div>
                  <div className="truncate text-[11.5px] muted">{a.detail}</div>
                </div>
              </motion.li>
            ))}
          </ul>
        </motion.div>
      </div>

      <div className="mt-4 grid grid-cols-1 gap-4 xl:grid-cols-3">
        <motion.div className="panel overflow-hidden xl:col-span-2" variants={cardMotion} custom={8} initial="hidden" animate="show">
          <div className="border-b px-4 py-3" style={{ borderColor: 'var(--border)' }}>
            <div className="text-[13.5px] font-semibold">Top products by revenue</div>
            <div className="text-[11.5px] muted">Dispatched in the last 90 days, with stock turnover</div>
          </div>
          <table className="w-full">
            <thead>
              <tr>
                <th className="th">SKU</th>
                <th className="th">Product</th>
                <th className="th text-right">Units sold</th>
                <th className="th text-right">Revenue</th>
                <th className="th text-right">Turnover</th>
              </tr>
            </thead>
            <tbody>
              {data.topProducts.map((p) => (
                <tr key={p.sku} className="transition-colors hover:bg-[var(--row-hover)]">
                  <td className="td font-mono text-[12px]">{p.sku}</td>
                  <td className="td">{p.name}</td>
                  <td className="td text-right tabular-nums">{fmtNum(p.unitsSold)}</td>
                  <td className="td text-right tabular-nums">{fmtMoney(p.revenue)}</td>
                  <td className="td text-right tabular-nums">{p.turnover.toFixed(2)}x</td>
                </tr>
              ))}
            </tbody>
          </table>
        </motion.div>

        <motion.div className="panel p-4" variants={cardMotion} custom={9} initial="hidden" animate="show">
          <div className="text-[13.5px] font-semibold">Stock value by category</div>
          <div className="text-[11.5px] muted">At cost, all warehouses</div>
          <div className="mt-3 space-y-2.5">
            {data.categories.map((c, i) => {
              const max = data.categories[0]?.stockValue || 1
              return (
                <div key={c.category}>
                  <div className="flex justify-between text-[12px]">
                    <span>{c.category}</span>
                    <span className="tabular-nums muted">{fmtMoney(c.stockValue)}</span>
                  </div>
                  <div className="mt-1 h-1.5 overflow-hidden rounded-full bg-zinc-100 dark:bg-zinc-800">
                    <motion.div className="h-full rounded-full bg-zinc-600 dark:bg-zinc-400" initial={{ width: 0 }} animate={{ width: `${(c.stockValue / max) * 100}%` }} transition={{ duration: 0.8, delay: 0.3 + i * 0.06 }} />
                  </div>
                </div>
              )
            })}
          </div>
          <div className="mt-4 flex items-center justify-between border-t pt-3 text-[12px]" style={{ borderColor: 'var(--border)' }}>
            <span className="muted">Total inventory value</span>
            <span className="font-semibold tabular-nums">{fmtMoney(k.inventoryValue)}</span>
          </div>
          <div className="mt-1 flex items-center justify-between text-[12px]">
            <span className="muted">Active customers</span>
            <span className="font-semibold tabular-nums">{k.activeCustomers}</span>
          </div>
          <div className="mt-3"><StatusPill status="Healthy" /></div>
        </motion.div>
      </div>
    </div>
  )
}
