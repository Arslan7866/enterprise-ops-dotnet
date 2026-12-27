import { useCallback, useEffect, useState } from 'react'
import { motion } from 'framer-motion'
import { Search, FileText, Check } from 'lucide-react'
import { api, qs, session, type AuditEntry, type Invoice, type Paged, type SalesOrder, type StatusCount } from '../lib/api'
import { fmtDate, fmtDateTime, fmtMoney, fmtMoneyExact } from '../lib/format'
import { Drawer, EmptyState, PageHeader, Pagination, Skeleton, SortHeader, StatusPill, Tabs, Toast } from '../components/ui'

type View = 'orders' | 'invoices' | 'audit'

const steps = ['Draft', 'Confirmed', 'Dispatched', 'Invoiced']

export function Orders() {
  const [view, setView] = useState<View>('orders')
  const [orders, setOrders] = useState<Paged<SalesOrder> | null>(null)
  const [invoices, setInvoices] = useState<Paged<Invoice> | null>(null)
  const [audit, setAudit] = useState<Paged<AuditEntry> | null>(null)
  const [pipeline, setPipeline] = useState<StatusCount[]>([])
  const [status, setStatus] = useState('')
  const [invStatus, setInvStatus] = useState('')
  const [search, setSearch] = useState('')
  const [debounced, setDebounced] = useState('')
  const [sort, setSort] = useState('')
  const [desc, setDesc] = useState(true)
  const [page, setPage] = useState(1)
  const pageSize = 12

  const [order, setOrder] = useState<SalesOrder | null>(null)
  const [invoice, setInvoice] = useState<Invoice | null>(null)
  const [busy, setBusy] = useState(false)
  const [toast, setToast] = useState<{ msg: string; tone: 'ok' | 'error' } | null>(null)

  const role = session.user?.role ?? ''
  const canManage = role === 'Admin' || role === 'OpsManager'
  const canDispatch = canManage || role === 'WarehouseStaff'

  useEffect(() => {
    const id = setTimeout(() => { setDebounced(search); setPage(1) }, 250)
    return () => clearTimeout(id)
  }, [search])

  const loadOrders = useCallback(async () => {
    const [data, pipe] = await Promise.all([
      api<Paged<SalesOrder>>('/api/orders' + qs({ status, search: debounced, sort, desc, page, pageSize })),
      api<StatusCount[]>('/api/orders/pipeline'),
    ])
    setOrders(data)
    setPipeline(pipe)
  }, [status, debounced, sort, desc, page])

  const loadInvoices = useCallback(async () => {
    setInvoices(await api<Paged<Invoice>>('/api/invoices' + qs({ status: invStatus, search: debounced, sort, desc, page, pageSize })))
  }, [invStatus, debounced, sort, desc, page])

  const loadAudit = useCallback(async () => {
    setAudit(await api<Paged<AuditEntry>>('/api/audit' + qs({ search: debounced, page, pageSize: 16 })))
  }, [debounced, page])

  useEffect(() => {
    const run = view === 'orders' ? loadOrders : view === 'invoices' ? loadInvoices : loadAudit
    run().catch((e) => setToast({ msg: e.message, tone: 'error' }))
  }, [view, loadOrders, loadInvoices, loadAudit])

  const onSort = (field: string) => {
    if (sort === field) setDesc(!desc)
    else { setSort(field); setDesc(false) }
  }

  const act = async (path: string, label: string) => {
    setBusy(true)
    try {
      const result = await api<SalesOrder | Invoice>(path, { method: 'POST' })
      if ('lines' in result && 'number' in result && result.number.startsWith('SO')) {
        setOrder(result as SalesOrder)
      } else if (order) {
        setOrder(await api<SalesOrder>(`/api/orders/${order.id}`))
      }
      setToast({ msg: label, tone: 'ok' })
      await Promise.all([loadOrders(), view === 'invoices' ? loadInvoices() : Promise.resolve()])
    } catch (e) {
      setToast({ msg: e instanceof Error ? e.message : 'Action failed', tone: 'error' })
    } finally {
      setBusy(false)
    }
  }

  const invoiceAction = async (inv: Invoice, action: 'issue' | 'pay' | 'void') => {
    setBusy(true)
    try {
      const updated = await api<Invoice>(`/api/invoices/${inv.id}/${action}`, { method: 'POST' })
      setInvoice(updated)
      setToast({ msg: `${updated.number} is now ${updated.status.toLowerCase()}.`, tone: 'ok' })
      await loadInvoices()
    } catch (e) {
      setToast({ msg: e instanceof Error ? e.message : 'Action failed', tone: 'error' })
    } finally {
      setBusy(false)
    }
  }

  const openInvoice = async (id: string) => setInvoice(await api<Invoice>(`/api/invoices/${id}`))

  const stepIndex = order ? steps.indexOf(order.status) : -1

  return (
    <div>
      <PageHeader title="Orders and invoices" subtitle="Sales order pipeline, invoicing and the audit trail" />

      <div className="mb-4 grid grid-cols-5 gap-3">
        {pipeline.map((p, i) => {
          const active = view === 'orders' && status === p.status
          return (
            <motion.button
              key={p.status}
              onClick={() => { setView('orders'); setStatus(active ? '' : p.status); setPage(1) }}
              className={`panel p-3 text-left transition-colors hover:border-zinc-400 ${active ? 'ring-2 ring-zinc-800 dark:ring-zinc-200' : ''}`}
              initial={{ opacity: 0, y: 6 }} animate={{ opacity: 1, y: 0 }} transition={{ delay: i * 0.04 }}
              whileHover={{ y: -1 }}
            >
              <div className="flex items-center justify-between">
                <StatusPill status={p.status} />
                <span className="text-[11px] muted">{fmtMoney(p.value)}</span>
              </div>
              <div className="mt-2 text-[20px] font-semibold tabular-nums">{p.count}</div>
            </motion.button>
          )
        })}
      </div>

      <div className="panel overflow-hidden">
        <div className="flex flex-wrap items-center justify-between gap-3 border-b px-3 pt-1" style={{ borderColor: 'var(--border)' }}>
          <Tabs<View>
            value={view}
            onChange={(v) => { setView(v); setPage(1); setSort('') }}
            tabs={[
              { key: 'orders', label: 'Sales orders', count: orders?.total },
              { key: 'invoices', label: 'Invoices', count: invoices?.total },
              { key: 'audit', label: 'Audit log' },
            ]}
          />
          <div className="flex items-center gap-2 py-1.5">
            <div className="relative">
              <Search size={13} className="pointer-events-none absolute left-2.5 top-1/2 -translate-y-1/2 muted" />
              <input className="input w-[240px] pl-7" placeholder={view === 'audit' ? 'Actor, reference or detail' : 'Order, invoice or customer'} value={search} onChange={(e) => setSearch(e.target.value)} />
            </div>
            {view === 'invoices' && (
              <select className="input" value={invStatus} onChange={(e) => { setInvStatus(e.target.value); setPage(1) }}>
                <option value="">All statuses</option>
                {['Draft', 'Issued', 'Overdue', 'Paid', 'Void'].map((s) => <option key={s}>{s}</option>)}
              </select>
            )}
          </div>
        </div>

        {view === 'orders' && (
          <>
            <table className="w-full">
              <thead>
                <tr>
                  <SortHeader label="Order" field="number" sort={sort} desc={desc} onSort={onSort} />
                  <SortHeader label="Customer" field="customer" sort={sort} desc={desc} onSort={onSort} />
                  <th className="th">Warehouse</th>
                  <SortHeader label="Date" field="date" sort={sort} desc={desc} onSort={onSort} />
                  <th className="th text-right">Lines</th>
                  <SortHeader label="Total" field="total" sort={sort} desc={desc} onSort={onSort} align="right" />
                  <SortHeader label="Status" field="status" sort={sort} desc={desc} onSort={onSort} />
                  <th className="th">Invoice</th>
                </tr>
              </thead>
              <tbody>
                {!orders && Array.from({ length: 8 }).map((_, i) => <tr key={i}><td className="td" colSpan={8}><Skeleton className="h-4" /></td></tr>)}
                {orders?.items.map((o, i) => (
                  <motion.tr key={o.id} onClick={() => setOrder(o)} className="cursor-pointer transition-colors hover:bg-[var(--row-hover)]" initial={{ opacity: 0 }} animate={{ opacity: 1 }} transition={{ delay: Math.min(i, 12) * 0.015 }}>
                    <td className="td font-mono text-[12px]">{o.number}</td>
                    <td className="td">{o.customerName}</td>
                    <td className="td font-mono text-[12px]">{o.warehouseCode}</td>
                    <td className="td muted">{fmtDate(o.orderedAt)}</td>
                    <td className="td text-right tabular-nums">{o.lineCount}</td>
                    <td className="td text-right font-medium tabular-nums">{fmtMoneyExact(o.total)}</td>
                    <td className="td"><StatusPill status={o.status} /></td>
                    <td className="td font-mono text-[12px] muted">{o.invoiceNumber ?? '-'}</td>
                  </motion.tr>
                ))}
              </tbody>
            </table>
            {orders && orders.items.length === 0 && <EmptyState text="No orders match." />}
            {orders && <Pagination page={page} pageSize={pageSize} total={orders.total} onPage={setPage} />}
          </>
        )}

        {view === 'invoices' && (
          <>
            <table className="w-full">
              <thead>
                <tr>
                  <SortHeader label="Invoice" field="number" sort={sort} desc={desc} onSort={onSort} />
                  <SortHeader label="Customer" field="customer" sort={sort} desc={desc} onSort={onSort} />
                  <th className="th">Order</th>
                  <SortHeader label="Issued" field="issued" sort={sort} desc={desc} onSort={onSort} />
                  <SortHeader label="Due" field="due" sort={sort} desc={desc} onSort={onSort} />
                  <SortHeader label="Total" field="total" sort={sort} desc={desc} onSort={onSort} align="right" />
                  <SortHeader label="Status" field="status" sort={sort} desc={desc} onSort={onSort} />
                </tr>
              </thead>
              <tbody>
                {!invoices && Array.from({ length: 8 }).map((_, i) => <tr key={i}><td className="td" colSpan={7}><Skeleton className="h-4" /></td></tr>)}
                {invoices?.items.map((inv, i) => (
                  <motion.tr key={inv.id} onClick={() => setInvoice(inv)} className="cursor-pointer transition-colors hover:bg-[var(--row-hover)]" initial={{ opacity: 0 }} animate={{ opacity: 1 }} transition={{ delay: Math.min(i, 12) * 0.015 }}>
                    <td className="td font-mono text-[12px]">{inv.number}</td>
                    <td className="td">{inv.customerName}</td>
                    <td className="td font-mono text-[12px] muted">{inv.orderNumber ?? '-'}</td>
                    <td className="td muted">{fmtDate(inv.issuedAt)}</td>
                    <td className={`td ${inv.overdue ? 'text-rose-600 dark:text-rose-400' : 'muted'}`}>{fmtDate(inv.dueAt)}</td>
                    <td className="td text-right font-medium tabular-nums">{fmtMoneyExact(inv.total)}</td>
                    <td className="td"><StatusPill status={inv.overdue ? 'Overdue' : inv.status} /></td>
                  </motion.tr>
                ))}
              </tbody>
            </table>
            {invoices && <Pagination page={page} pageSize={pageSize} total={invoices.total} onPage={setPage} />}
          </>
        )}

        {view === 'audit' && (
          <>
            <table className="w-full">
              <thead>
                <tr>
                  <th className="th">When</th>
                  <th className="th">Actor</th>
                  <th className="th">Action</th>
                  <th className="th">Entity</th>
                  <th className="th">Reference</th>
                  <th className="th">Detail</th>
                </tr>
              </thead>
              <tbody>
                {audit?.items.map((a, i) => (
                  <motion.tr key={a.id} className="transition-colors hover:bg-[var(--row-hover)]" initial={{ opacity: 0 }} animate={{ opacity: 1 }} transition={{ delay: Math.min(i, 16) * 0.015 }}>
                    <td className="td text-[12px] muted">{fmtDateTime(a.createdAt)}</td>
                    <td className="td">{a.actor}</td>
                    <td className="td font-mono text-[12px]">{a.action}</td>
                    <td className="td muted">{a.entity}</td>
                    <td className="td font-mono text-[12px]">{a.entityRef}</td>
                    <td className="td muted">{a.detail}</td>
                  </motion.tr>
                ))}
              </tbody>
            </table>
            {audit && <Pagination page={page} pageSize={16} total={audit.total} onPage={setPage} />}
          </>
        )}
      </div>

      <Drawer
        open={!!order}
        onClose={() => setOrder(null)}
        width={560}
        title={order ? <span className="font-mono">{order.number}</span> : ''}
        subtitle={order ? `${order.customerName} - ships from ${order.warehouseCode}` : ''}
        footer={order && (
          <>
            {order.status === 'Draft' && <button className="btn" disabled={!canManage || busy} onClick={() => act(`/api/orders/${order.id}/cancel`, `${order.number} cancelled.`)}>Cancel order</button>}
            {order.status === 'Confirmed' && <button className="btn" disabled={!canManage || busy} onClick={() => act(`/api/orders/${order.id}/cancel`, `${order.number} cancelled, reservation released.`)}>Cancel order</button>}
            {order.status === 'Draft' && <button className="btn btn-primary" disabled={!canManage || busy} onClick={() => act(`/api/orders/${order.id}/confirm`, `${order.number} confirmed and stock reserved.`)}>Confirm and reserve</button>}
            {order.status === 'Confirmed' && <button className="btn btn-primary" disabled={!canDispatch || busy} onClick={() => act(`/api/orders/${order.id}/dispatch`, `${order.number} dispatched.`)}>Dispatch</button>}
            {order.status === 'Dispatched' && <button className="btn btn-primary" disabled={!canManage || busy} onClick={() => act(`/api/orders/${order.id}/invoice`, `Invoice generated for ${order.number}.`)}><FileText size={13} /> Generate invoice</button>}
            {order.status === 'Invoiced' && order.invoiceId && <button className="btn" onClick={() => openInvoice(order.invoiceId!)}><FileText size={13} /> View {order.invoiceNumber}</button>}
          </>
        )}
      >
        {order && (
          <div>
            <div className="flex items-center">
              {steps.map((s, i) => {
                const done = order.status !== 'Cancelled' && i <= stepIndex
                return (
                  <div key={s} className="flex flex-1 items-center last:flex-none">
                    <div className="flex flex-col items-center">
                      <motion.div
                        className={`flex h-6 w-6 items-center justify-center rounded-full border text-[11px] ${done ? 'border-zinc-800 bg-zinc-800 text-white dark:border-zinc-200 dark:bg-zinc-200 dark:text-zinc-900' : 'muted'}`}
                        style={{ borderColor: done ? undefined : 'var(--border-strong)' }}
                        initial={{ scale: 0.8 }} animate={{ scale: 1 }} transition={{ delay: i * 0.08 }}
                      >
                        {done ? <Check size={12} /> : i + 1}
                      </motion.div>
                      <span className={`mt-1 text-[11px] ${done ? '' : 'muted'}`}>{s}</span>
                    </div>
                    {i < steps.length - 1 && (
                      <div className="mx-2 mb-4 h-px flex-1 bg-zinc-200 dark:bg-zinc-700">
                        <motion.div className="h-px bg-zinc-800 dark:bg-zinc-200" initial={{ width: 0 }} animate={{ width: i < stepIndex && order.status !== 'Cancelled' ? '100%' : 0 }} transition={{ duration: 0.4, delay: 0.15 + i * 0.1 }} />
                      </div>
                    )}
                  </div>
                )
              })}
            </div>
            {order.status === 'Cancelled' && <div className="mt-3"><StatusPill status="Cancelled" /></div>}

            <dl className="mt-5 grid grid-cols-2 gap-x-4 gap-y-2 text-[12.5px]">
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Ordered</dt><dd>{fmtDateTime(order.orderedAt)}</dd></div>
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Confirmed</dt><dd>{order.confirmedAt ? fmtDateTime(order.confirmedAt) : '-'}</dd></div>
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Dispatched</dt><dd>{order.dispatchedAt ? fmtDateTime(order.dispatchedAt) : '-'}</dd></div>
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Status</dt><dd><StatusPill status={order.status} /></dd></div>
            </dl>
            {order.notes && <p className="mt-3 text-[12.5px] muted">{order.notes}</p>}

            <div className="mt-5 overflow-hidden rounded-lg border" style={{ borderColor: 'var(--border)' }}>
              <table className="w-full">
                <thead>
                  <tr>
                    <th className="th">SKU</th>
                    <th className="th">Item</th>
                    <th className="th text-right">Qty</th>
                    <th className="th text-right">Price</th>
                    <th className="th text-right">Total</th>
                  </tr>
                </thead>
                <tbody>
                  {order.lines.map((l, i) => (
                    <motion.tr key={l.productId} initial={{ opacity: 0, x: 6 }} animate={{ opacity: 1, x: 0 }} transition={{ delay: 0.1 + i * 0.04 }}>
                      <td className="td font-mono text-[12px]">{l.sku}</td>
                      <td className="td">{l.productName}</td>
                      <td className="td text-right tabular-nums">{l.quantity}</td>
                      <td className="td text-right tabular-nums">{fmtMoneyExact(l.unitPrice)}</td>
                      <td className="td text-right tabular-nums">{fmtMoneyExact(l.lineTotal)}</td>
                    </motion.tr>
                  ))}
                </tbody>
              </table>
              <div className="flex justify-between px-3 py-2 text-[13px] font-semibold" style={{ background: 'var(--surface-2)' }}>
                <span>Order total</span><span className="tabular-nums">{fmtMoneyExact(order.total)}</span>
              </div>
            </div>
          </div>
        )}
      </Drawer>

      <Drawer
        open={!!invoice}
        onClose={() => setInvoice(null)}
        width={540}
        title={invoice ? <span className="font-mono">{invoice.number}</span> : ''}
        subtitle={invoice ? `${invoice.customerName}${invoice.orderNumber ? ' - ' + invoice.orderNumber : ''}` : ''}
        footer={invoice && (
          <>
            {invoice.status !== 'Paid' && invoice.status !== 'Void' && role === 'Admin' && <button className="btn" disabled={busy} onClick={() => invoiceAction(invoice, 'void')}>Void</button>}
            {invoice.status === 'Draft' && <button className="btn btn-primary" disabled={!canManage || busy} onClick={() => invoiceAction(invoice, 'issue')}>Issue invoice</button>}
            {invoice.status === 'Issued' && <button className="btn btn-primary" disabled={!canManage || busy} onClick={() => invoiceAction(invoice, 'pay')}>Mark as paid</button>}
          </>
        )}
      >
        {invoice && (
          <div>
            <div className="flex items-center justify-between">
              <StatusPill status={invoice.overdue ? 'Overdue' : invoice.status} />
              <span className="text-[22px] font-semibold tabular-nums">{fmtMoneyExact(invoice.total)}</span>
            </div>
            <dl className="mt-4 grid grid-cols-2 gap-x-4 gap-y-2 text-[12.5px]">
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Issued</dt><dd>{fmtDate(invoice.issuedAt)}</dd></div>
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Due</dt><dd>{fmtDate(invoice.dueAt)}</dd></div>
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Paid</dt><dd>{invoice.paidAt ? fmtDate(invoice.paidAt) : '-'}</dd></div>
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Tax</dt><dd className="tabular-nums">{fmtMoneyExact(invoice.tax)}</dd></div>
            </dl>
            <div className="mt-5 overflow-hidden rounded-lg border" style={{ borderColor: 'var(--border)' }}>
              <table className="w-full">
                <thead><tr><th className="th">Description</th><th className="th text-right">Qty</th><th className="th text-right">Price</th><th className="th text-right">Total</th></tr></thead>
                <tbody>
                  {invoice.lines.map((l, i) => (
                    <tr key={i}>
                      <td className="td">{l.description}</td>
                      <td className="td text-right tabular-nums">{l.quantity}</td>
                      <td className="td text-right tabular-nums">{fmtMoneyExact(l.unitPrice)}</td>
                      <td className="td text-right tabular-nums">{fmtMoneyExact(l.lineTotal)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        )}
      </Drawer>

      <Toast message={toast?.msg ?? null} tone={toast?.tone} onDone={() => setToast(null)} />
    </div>
  )
}
