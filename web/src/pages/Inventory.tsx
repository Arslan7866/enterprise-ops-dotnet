import { useCallback, useEffect, useMemo, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { motion } from 'framer-motion'
import { Search, SlidersHorizontal, ArrowLeftRight } from 'lucide-react'
import { api, qs, session, type InventoryRow, type Movement, type Paged, type Warehouse } from '../lib/api'
import { fmtDateTime, fmtMoney, fmtMoneyExact, fmtNum } from '../lib/format'
import { Drawer, EmptyState, Modal, PageHeader, Pagination, Skeleton, SortHeader, StatusPill, Tabs, Toast } from '../components/ui'

type StatusTab = '' | 'Healthy' | 'Watch' | 'Low' | 'OutOfStock'

const movementTone: Record<string, string> = {
  Receipt: 'text-emerald-600 dark:text-emerald-400',
  TransferIn: 'text-emerald-600 dark:text-emerald-400',
  Dispatch: 'text-rose-600 dark:text-rose-400',
  TransferOut: 'text-rose-600 dark:text-rose-400',
  Reserve: 'text-amber-600 dark:text-amber-400',
  Release: 'text-sky-600 dark:text-sky-400',
  Adjustment: 'text-zinc-600 dark:text-zinc-300',
}

export function Inventory() {
  const [params, setParams] = useSearchParams()
  const [rows, setRows] = useState<Paged<InventoryRow> | null>(null)
  const [warehouses, setWarehouses] = useState<Warehouse[]>([])
  const [categories, setCategories] = useState<string[]>([])
  const [warehouseId, setWarehouseId] = useState('')
  const [category, setCategory] = useState('')
  const [status, setStatus] = useState<StatusTab>((params.get('status') as StatusTab) ?? '')
  const [search, setSearch] = useState(params.get('search') ?? '')
  const [debounced, setDebounced] = useState(search)
  const [sort, setSort] = useState('sku')
  const [desc, setDesc] = useState(false)
  const [page, setPage] = useState(1)
  const pageSize = 14

  const [selected, setSelected] = useState<InventoryRow | null>(null)
  const [movements, setMovements] = useState<Movement[] | null>(null)
  const [adjusting, setAdjusting] = useState<InventoryRow | null>(null)
  const [delta, setDelta] = useState('')
  const [note, setNote] = useState('')
  const [saving, setSaving] = useState(false)
  const [toast, setToast] = useState<{ msg: string; tone: 'ok' | 'error' } | null>(null)
  const [transferOpen, setTransferOpen] = useState(false)

  const canAdjust = ['Admin', 'OpsManager', 'WarehouseStaff'].includes(session.user?.role ?? '')

  useEffect(() => {
    api<Warehouse[]>('/api/inventory/warehouses').then(setWarehouses)
    api<string[]>('/api/inventory/categories').then(setCategories)
  }, [])

  useEffect(() => {
    const id = setTimeout(() => { setDebounced(search); setPage(1) }, 250)
    return () => clearTimeout(id)
  }, [search])

  const load = useCallback(async () => {
    const data = await api<Paged<InventoryRow>>('/api/inventory' + qs({ warehouseId, category, status, search: debounced, sort, desc, page, pageSize }))
    setRows(data)
  }, [warehouseId, category, status, debounced, sort, desc, page])

  useEffect(() => { load().catch((e) => setToast({ msg: e.message, tone: 'error' })) }, [load])

  useEffect(() => {
    if (!selected) { setMovements(null); return }
    setMovements(null)
    api<Movement[]>(`/api/inventory/${selected.balanceId}/movements?take=40`).then(setMovements)
  }, [selected])

  const onSort = (field: string) => {
    if (sort === field) setDesc(!desc)
    else { setSort(field); setDesc(false) }
  }

  const changeStatus = (s: StatusTab) => {
    setStatus(s)
    setPage(1)
    const next = new URLSearchParams(params)
    if (s) next.set('status', s); else next.delete('status')
    setParams(next, { replace: true })
  }

  const submitAdjust = async () => {
    if (!adjusting) return
    const qty = Number(delta)
    if (!Number.isInteger(qty) || qty === 0) { setToast({ msg: 'Enter a whole number other than zero.', tone: 'error' }); return }
    setSaving(true)
    try {
      const updated = await api<InventoryRow>('/api/inventory/adjust', {
        method: 'POST',
        body: JSON.stringify({ warehouseId: adjusting.warehouseId, productId: adjusting.productId, quantityDelta: qty, note: note || null }),
      })
      setToast({ msg: `${updated.sku} at ${updated.warehouseCode} is now ${fmtNum(updated.onHand)} on hand.`, tone: 'ok' })
      setAdjusting(null)
      setDelta('')
      setNote('')
      if (selected?.balanceId === updated.balanceId) {
        setSelected(updated)
        api<Movement[]>(`/api/inventory/${updated.balanceId}/movements?take=40`).then(setMovements)
      }
      await load()
      api<Warehouse[]>('/api/inventory/warehouses').then(setWarehouses)
    } catch (e) {
      setToast({ msg: e instanceof Error ? e.message : 'Adjustment failed', tone: 'error' })
    } finally {
      setSaving(false)
    }
  }

  const summary = useMemo(() => {
    if (!rows) return null
    return rows
  }, [rows])

  const preview = adjusting && delta !== '' && Number.isFinite(Number(delta)) ? adjusting.onHand + Number(delta) : null

  return (
    <div>
      <PageHeader
        title="Inventory and stock ledger"
        subtitle="On hand, reserved and available quantities per warehouse"
        actions={
          <>
            <button className="btn" onClick={() => setTransferOpen(true)} disabled={!canAdjust}><ArrowLeftRight size={13} /> Transfer</button>
          </>
        }
      />

      <div className="mb-4 grid grid-cols-3 gap-3">
        {warehouses.map((wh, i) => (
          <motion.button
            key={wh.id}
            onClick={() => { setWarehouseId(warehouseId === wh.id ? '' : wh.id); setPage(1) }}
            className={`panel p-3 text-left transition-colors hover:border-zinc-400 ${warehouseId === wh.id ? 'ring-2 ring-zinc-800 dark:ring-zinc-200' : ''}`}
            initial={{ opacity: 0, y: 6 }} animate={{ opacity: 1, y: 0 }} transition={{ delay: i * 0.05 }}
          >
            <div className="flex items-center justify-between">
              <div className="text-[13px] font-medium">{wh.name}</div>
              <span className="font-mono text-[11px] muted">{wh.code}</span>
            </div>
            <div className="mt-1 flex items-baseline justify-between">
              <span className="text-[18px] font-semibold tabular-nums">{fmtNum(wh.onHandUnits)} <span className="text-[11px] font-normal muted">units</span></span>
              <span className="text-[11.5px] muted">{wh.utilization.toFixed(1)}% used</span>
            </div>
          </motion.button>
        ))}
      </div>

      <div className="panel overflow-hidden">
        <div className="flex flex-wrap items-center justify-between gap-3 border-b px-3 pt-1" style={{ borderColor: 'var(--border)' }}>
          <Tabs<StatusTab>
            value={status}
            onChange={changeStatus}
            tabs={[
              { key: '', label: 'All' },
              { key: 'Healthy', label: 'Healthy' },
              { key: 'Watch', label: 'Watch' },
              { key: 'Low', label: 'Low' },
              { key: 'OutOfStock', label: 'Out of stock' },
            ]}
          />
          <div className="flex items-center gap-2 py-1.5">
            <div className="relative">
              <Search size={13} className="pointer-events-none absolute left-2.5 top-1/2 -translate-y-1/2 muted" />
              <input className="input w-[220px] pl-7" placeholder="SKU or item name" value={search} onChange={(e) => setSearch(e.target.value)} />
            </div>
            <select className="input" value={warehouseId} onChange={(e) => { setWarehouseId(e.target.value); setPage(1) }}>
              <option value="">All warehouses</option>
              {warehouses.map((w) => <option key={w.id} value={w.id}>{w.code} - {w.name}</option>)}
            </select>
            <select className="input" value={category} onChange={(e) => { setCategory(e.target.value); setPage(1) }}>
              <option value="">All categories</option>
              {categories.map((c) => <option key={c} value={c}>{c}</option>)}
            </select>
            <span className="flex items-center gap-1 text-[12px] muted"><SlidersHorizontal size={13} /> {summary ? summary.total : ''} lines</span>
          </div>
        </div>

        <div className="overflow-x-auto">
          <table className="w-full">
            <thead>
              <tr>
                <SortHeader label="SKU" field="sku" sort={sort} desc={desc} onSort={onSort} />
                <SortHeader label="Item" field="name" sort={sort} desc={desc} onSort={onSort} />
                <SortHeader label="Warehouse" field="warehouse" sort={sort} desc={desc} onSort={onSort} />
                <SortHeader label="On hand" field="onhand" sort={sort} desc={desc} onSort={onSort} align="right" />
                <th className="th text-right">Reserved</th>
                <SortHeader label="Available" field="available" sort={sort} desc={desc} onSort={onSort} align="right" />
                <th className="th text-right">Reorder pt</th>
                <SortHeader label="Stock value" field="value" sort={sort} desc={desc} onSort={onSort} align="right" />
                <th className="th">Status</th>
                <th className="th"></th>
              </tr>
            </thead>
            <tbody>
              {!rows && Array.from({ length: 8 }).map((_, i) => (
                <tr key={i}><td className="td" colSpan={10}><Skeleton className="h-4 w-full" /></td></tr>
              ))}
              {rows?.items.map((r, i) => (
                <motion.tr
                  key={r.balanceId}
                  onClick={() => setSelected(r)}
                  className={`cursor-pointer transition-colors hover:bg-[var(--row-hover)] ${selected?.balanceId === r.balanceId ? 'bg-[var(--row-hover)]' : ''}`}
                  initial={{ opacity: 0 }} animate={{ opacity: 1 }} transition={{ duration: 0.2, delay: Math.min(i, 14) * 0.015 }}
                >
                  <td className="td font-mono text-[12px]">{r.sku}</td>
                  <td className="td">{r.productName}</td>
                  <td className="td"><span className="font-mono text-[12px]">{r.warehouseCode}</span></td>
                  <td className="td text-right tabular-nums">{fmtNum(r.onHand)}</td>
                  <td className="td text-right tabular-nums muted">{fmtNum(r.reserved)}</td>
                  <td className="td text-right font-medium tabular-nums">{fmtNum(r.available)}</td>
                  <td className="td text-right tabular-nums muted">{fmtNum(r.reorderPoint)}</td>
                  <td className="td text-right tabular-nums">{fmtMoney(r.stockValue)}</td>
                  <td className="td"><StatusPill status={r.status} /></td>
                  <td className="td text-right">
                    <button
                      className="btn h-6 px-2 text-[11.5px]"
                      disabled={!canAdjust}
                      onClick={(e) => { e.stopPropagation(); setAdjusting(r); setDelta(''); setNote('') }}
                    >
                      Adjust
                    </button>
                  </td>
                </motion.tr>
              ))}
            </tbody>
          </table>
          {rows && rows.items.length === 0 && <EmptyState text="No stock lines match these filters." />}
        </div>
        {rows && <Pagination page={page} pageSize={pageSize} total={rows.total} onPage={setPage} />}
      </div>

      <Drawer
        open={!!selected}
        onClose={() => setSelected(null)}
        title={selected ? <span className="font-mono">{selected.sku}</span> : ''}
        subtitle={selected ? `${selected.productName} - ${selected.warehouseName}` : ''}
        footer={selected && (
          <button className="btn btn-primary" disabled={!canAdjust} onClick={() => { setAdjusting(selected); setDelta(''); setNote('') }}>Adjust stock</button>
        )}
      >
        {selected && (
          <div>
            <div className="grid grid-cols-4 gap-2">
              {[
                ['On hand', selected.onHand],
                ['Reserved', selected.reserved],
                ['Available', selected.available],
                ['Reorder pt', selected.reorderPoint],
              ].map(([label, value], i) => (
                <motion.div key={label} className="rounded-lg border p-2.5" style={{ borderColor: 'var(--border)' }} initial={{ opacity: 0, y: 6 }} animate={{ opacity: 1, y: 0 }} transition={{ delay: 0.1 + i * 0.04 }}>
                  <div className="text-[11px] muted">{label}</div>
                  <div className="mt-0.5 text-[17px] font-semibold tabular-nums">{fmtNum(Number(value))}</div>
                </motion.div>
              ))}
            </div>
            <dl className="mt-4 grid grid-cols-2 gap-x-4 gap-y-2 text-[12.5px]">
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Category</dt><dd>{selected.category}</dd></div>
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Status</dt><dd><StatusPill status={selected.status} /></dd></div>
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Unit cost</dt><dd className="tabular-nums">{fmtMoneyExact(selected.unitCost)}</dd></div>
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Unit price</dt><dd className="tabular-nums">{fmtMoneyExact(selected.unitPrice)}</dd></div>
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Stock value</dt><dd className="tabular-nums">{fmtMoney(selected.stockValue)}</dd></div>
              <div className="flex justify-between border-b pb-1.5" style={{ borderColor: 'var(--border)' }}><dt className="muted">Last change</dt><dd>{fmtDateTime(selected.updatedAt)}</dd></div>
            </dl>

            <div className="mt-5 text-[13px] font-semibold">Movement history</div>
            <div className="mt-2 overflow-hidden rounded-lg border" style={{ borderColor: 'var(--border)' }}>
              <table className="w-full">
                <thead>
                  <tr>
                    <th className="th">When</th>
                    <th className="th">Type</th>
                    <th className="th text-right">Qty</th>
                    <th className="th text-right">On hand</th>
                    <th className="th">Reference</th>
                  </tr>
                </thead>
                <tbody>
                  {!movements && <tr><td className="td" colSpan={5}><Skeleton className="h-4" /></td></tr>}
                  {movements?.map((m, i) => (
                    <motion.tr key={m.id} initial={{ opacity: 0, x: 6 }} animate={{ opacity: 1, x: 0 }} transition={{ delay: i * 0.02 }} className="hover:bg-[var(--row-hover)]">
                      <td className="td text-[12px] muted">{fmtDateTime(m.createdAt)}</td>
                      <td className={`td text-[12px] font-medium ${movementTone[m.type] ?? ''}`}>{m.type}</td>
                      <td className="td text-right tabular-nums">{m.type === 'Reserve' || m.type === 'Release' ? m.quantity : m.quantity > 0 ? `+${m.quantity}` : m.quantity}</td>
                      <td className="td text-right tabular-nums">{fmtNum(m.onHandAfter)}</td>
                      <td className="td font-mono text-[11.5px]">{m.reference ?? m.note ?? '-'}</td>
                    </motion.tr>
                  ))}
                  {movements && movements.length === 0 && <tr><td className="td muted" colSpan={5}>No movements recorded yet.</td></tr>}
                </tbody>
              </table>
            </div>
          </div>
        )}
      </Drawer>

      <Modal
        open={!!adjusting}
        onClose={() => setAdjusting(null)}
        title="Adjust stock"
        footer={
          <>
            <button className="btn" onClick={() => setAdjusting(null)}>Cancel</button>
            <button className="btn btn-primary" onClick={submitAdjust} disabled={saving}>{saving ? 'Saving...' : 'Save adjustment'}</button>
          </>
        }
      >
        {adjusting && (
          <div className="space-y-3">
            <div className="rounded-lg border p-3 text-[12.5px]" style={{ borderColor: 'var(--border)', background: 'var(--surface-2)' }}>
              <div className="font-mono">{adjusting.sku}</div>
              <div className="muted">{adjusting.productName} - {adjusting.warehouseCode}</div>
              <div className="mt-2 flex gap-4">
                <span>On hand <b className="tabular-nums">{fmtNum(adjusting.onHand)}</b></span>
                <span>Reserved <b className="tabular-nums">{fmtNum(adjusting.reserved)}</b></span>
              </div>
            </div>
            <label className="block">
              <span className="mb-1 block text-[12px] font-medium">Quantity change</span>
              <input className="input w-full" type="number" step={1} placeholder="e.g. -3 or 25" value={delta} onChange={(e) => setDelta(e.target.value)} autoFocus />
            </label>
            <label className="block">
              <span className="mb-1 block text-[12px] font-medium">Reason</span>
              <input className="input w-full" placeholder="Cycle count, damaged, found stock..." value={note} onChange={(e) => setNote(e.target.value)} />
            </label>
            {preview !== null && (
              <motion.div initial={{ opacity: 0 }} animate={{ opacity: 1 }} className="text-[12.5px]">
                New on hand: <b className={`tabular-nums ${preview < adjusting.reserved ? 'text-rose-600' : ''}`}>{fmtNum(preview)}</b>
                {preview < adjusting.reserved && <span className="ml-2 text-rose-600">below reserved quantity</span>}
              </motion.div>
            )}
          </div>
        )}
      </Modal>

      <TransferModal open={transferOpen} onClose={() => setTransferOpen(false)} warehouses={warehouses} rows={rows?.items ?? []} onDone={async (msg, tone) => { setToast({ msg, tone }); if (tone === 'ok') await load() }} />

      <Toast message={toast?.msg ?? null} tone={toast?.tone} onDone={() => setToast(null)} />
    </div>
  )
}

function TransferModal({ open, onClose, warehouses, rows, onDone }: {
  open: boolean
  onClose: () => void
  warehouses: Warehouse[]
  rows: InventoryRow[]
  onDone: (msg: string, tone: 'ok' | 'error') => void
}) {
  const products = useMemo(() => {
    const map = new Map<string, string>()
    rows.forEach((r) => map.set(r.productId, `${r.sku} - ${r.productName}`))
    return [...map.entries()]
  }, [rows])
  const [productId, setProductId] = useState('')
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [qty, setQty] = useState('')

  useEffect(() => {
    if (!open) return
    setProductId(products[0]?.[0] ?? '')
    setFrom(warehouses[0]?.id ?? '')
    setTo(warehouses[1]?.id ?? '')
    setQty('')
  }, [open, products, warehouses])

  const submit = async () => {
    try {
      await api('/api/inventory/transfer', { method: 'POST', body: JSON.stringify({ productId, fromWarehouseId: from, toWarehouseId: to, quantity: Number(qty) }) })
      onDone('Transfer posted.', 'ok')
      onClose()
    } catch (e) {
      onDone(e instanceof Error ? e.message : 'Transfer failed', 'error')
    }
  }

  return (
    <Modal open={open} onClose={onClose} title="Transfer between warehouses" footer={<><button className="btn" onClick={onClose}>Cancel</button><button className="btn btn-primary" onClick={submit}>Transfer</button></>}>
      <div className="space-y-3">
        <label className="block"><span className="mb-1 block text-[12px] font-medium">Item</span>
          <select className="input w-full" value={productId} onChange={(e) => setProductId(e.target.value)}>{products.map(([id, label]) => <option key={id} value={id}>{label}</option>)}</select>
        </label>
        <div className="grid grid-cols-2 gap-3">
          <label className="block"><span className="mb-1 block text-[12px] font-medium">From</span>
            <select className="input w-full" value={from} onChange={(e) => setFrom(e.target.value)}>{warehouses.map((w) => <option key={w.id} value={w.id}>{w.code}</option>)}</select>
          </label>
          <label className="block"><span className="mb-1 block text-[12px] font-medium">To</span>
            <select className="input w-full" value={to} onChange={(e) => setTo(e.target.value)}>{warehouses.map((w) => <option key={w.id} value={w.id}>{w.code}</option>)}</select>
          </label>
        </div>
        <label className="block"><span className="mb-1 block text-[12px] font-medium">Quantity</span>
          <input className="input w-full" type="number" value={qty} onChange={(e) => setQty(e.target.value)} />
        </label>
        <p className="text-[11.5px] muted">Only available (unreserved) stock can be moved. The item list shows products on the current page.</p>
      </div>
    </Modal>
  )
}
