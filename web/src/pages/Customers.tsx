import { useCallback, useEffect, useState } from 'react'
import { motion } from 'framer-motion'
import { Search } from 'lucide-react'
import { api, qs, type Customer, type Paged, type SalesOrder } from '../lib/api'
import { fmtDate, fmtMoney, fmtMoneyExact } from '../lib/format'
import { Drawer, EmptyState, PageHeader, Pagination, Skeleton, SortHeader, StatusPill } from '../components/ui'

export function Customers() {
  const [data, setData] = useState<Paged<Customer> | null>(null)
  const [search, setSearch] = useState('')
  const [debounced, setDebounced] = useState('')
  const [sort, setSort] = useState('name')
  const [desc, setDesc] = useState(false)
  const [page, setPage] = useState(1)
  const [selected, setSelected] = useState<Customer | null>(null)
  const [orders, setOrders] = useState<SalesOrder[] | null>(null)
  const pageSize = 14

  useEffect(() => {
    const id = setTimeout(() => { setDebounced(search); setPage(1) }, 250)
    return () => clearTimeout(id)
  }, [search])

  const load = useCallback(async () => {
    setData(await api<Paged<Customer>>('/api/customers' + qs({ search: debounced, sort, desc, page, pageSize })))
  }, [debounced, sort, desc, page])

  useEffect(() => { load() }, [load])

  useEffect(() => {
    if (!selected) return
    setOrders(null)
    api<Paged<SalesOrder>>(`/api/orders?customerId=${selected.id}&pageSize=8`).then((r) => setOrders(r.items))
  }, [selected])

  const onSort = (field: string) => {
    if (sort === field) setDesc(!desc)
    else { setSort(field); setDesc(field === 'value' || field === 'outstanding') }
  }

  return (
    <div>
      <PageHeader title="Customers" subtitle="Accounts, lifetime value and open receivables" />
      <div className="panel overflow-hidden">
        <div className="flex items-center justify-between border-b px-3 py-2" style={{ borderColor: 'var(--border)' }}>
          <span className="text-[12.5px] muted">{data ? `${data.total} customers` : ''}</span>
          <div className="relative">
            <Search size={13} className="pointer-events-none absolute left-2.5 top-1/2 -translate-y-1/2 muted" />
            <input className="input w-[260px] pl-7" placeholder="Name, code, contact or city" value={search} onChange={(e) => setSearch(e.target.value)} />
          </div>
        </div>
        <table className="w-full">
          <thead>
            <tr>
              <SortHeader label="Code" field="code" sort={sort} desc={desc} onSort={onSort} />
              <SortHeader label="Customer" field="name" sort={sort} desc={desc} onSort={onSort} />
              <th className="th">Contact</th>
              <SortHeader label="City" field="city" sort={sort} desc={desc} onSort={onSort} />
              <th className="th">Segment</th>
              <SortHeader label="Orders" field="orders" sort={sort} desc={desc} onSort={onSort} align="right" />
              <SortHeader label="Lifetime value" field="value" sort={sort} desc={desc} onSort={onSort} align="right" />
              <SortHeader label="Outstanding" field="outstanding" sort={sort} desc={desc} onSort={onSort} align="right" />
              <th className="th text-right">Terms</th>
            </tr>
          </thead>
          <tbody>
            {!data && Array.from({ length: 8 }).map((_, i) => <tr key={i}><td className="td" colSpan={9}><Skeleton className="h-4" /></td></tr>)}
            {data?.items.map((c, i) => (
              <motion.tr key={c.id} onClick={() => setSelected(c)} className="cursor-pointer transition-colors hover:bg-[var(--row-hover)]" initial={{ opacity: 0 }} animate={{ opacity: 1 }} transition={{ delay: Math.min(i, 14) * 0.015 }}>
                <td className="td font-mono text-[12px]">{c.code}</td>
                <td className="td font-medium">{c.name}</td>
                <td className="td muted">{c.contactName}</td>
                <td className="td">{c.city}</td>
                <td className="td muted">{c.segment}</td>
                <td className="td text-right tabular-nums">{c.orderCount}</td>
                <td className="td text-right tabular-nums">{fmtMoney(c.lifetimeValue)}</td>
                <td className={`td text-right tabular-nums ${c.outstanding > 0 ? 'text-amber-700 dark:text-amber-400' : 'muted'}`}>{fmtMoney(c.outstanding)}</td>
                <td className="td text-right muted">{c.paymentTermsDays} days</td>
              </motion.tr>
            ))}
          </tbody>
        </table>
        {data && data.items.length === 0 && <EmptyState text="No customers match." />}
        {data && <Pagination page={page} pageSize={pageSize} total={data.total} onPage={setPage} />}
      </div>

      <Drawer open={!!selected} onClose={() => setSelected(null)} title={selected?.name ?? ''} subtitle={selected ? `${selected.code} - ${selected.segment}` : ''}>
        {selected && (
          <div>
            <dl className="grid grid-cols-2 gap-x-4 gap-y-2 text-[12.5px]">
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Contact</dt><dd>{selected.contactName}</dd></div>
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">City</dt><dd>{selected.city}</dd></div>
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Email</dt><dd>{selected.email}</dd></div>
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Phone</dt><dd>{selected.phone}</dd></div>
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Lifetime value</dt><dd className="tabular-nums">{fmtMoney(selected.lifetimeValue)}</dd></div>
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Outstanding</dt><dd className="tabular-nums">{fmtMoney(selected.outstanding)}</dd></div>
            </dl>
            <div className="mt-5 text-[13px] font-semibold">Recent orders</div>
            <div className="mt-2 overflow-hidden rounded-lg border" style={{ borderColor: 'var(--border)' }}>
              <table className="w-full">
                <thead><tr><th className="th">Order</th><th className="th">Date</th><th className="th text-right">Total</th><th className="th">Status</th></tr></thead>
                <tbody>
                  {!orders && <tr><td className="td" colSpan={4}><Skeleton className="h-4" /></td></tr>}
                  {orders?.map((o) => (
                    <tr key={o.id}>
                      <td className="td font-mono text-[12px]">{o.number}</td>
                      <td className="td muted">{fmtDate(o.orderedAt)}</td>
                      <td className="td text-right tabular-nums">{fmtMoneyExact(o.total)}</td>
                      <td className="td"><StatusPill status={o.status} /></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        )}
      </Drawer>
    </div>
  )
}
