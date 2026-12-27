export interface User {
  id: string
  email: string
  displayName: string
  role: 'Admin' | 'OpsManager' | 'WarehouseStaff'
  tenantId: string
  tenantName: string
}

export interface AuthResponse {
  accessToken: string
  refreshToken: string
  expiresAt: string
  user: User
}

export interface Paged<T> {
  items: T[]
  page: number
  pageSize: number
  total: number
  totalPages: number
}

export interface Warehouse {
  id: string
  code: string
  name: string
  city: string
  capacityUnits: number
  onHandUnits: number
  utilization: number
}

export interface InventoryRow {
  balanceId: string
  productId: string
  sku: string
  productName: string
  category: string
  unit: string
  warehouseId: string
  warehouseCode: string
  warehouseName: string
  onHand: number
  reserved: number
  available: number
  reorderPoint: number
  status: 'Healthy' | 'Watch' | 'Low' | 'OutOfStock'
  unitCost: number
  unitPrice: number
  stockValue: number
  updatedAt: string
}

export interface Movement {
  id: string
  type: string
  quantity: number
  onHandAfter: number
  reservedAfter: number
  warehouseCode: string
  sku: string
  reference: string | null
  note: string | null
  actor: string
  createdAt: string
}

export interface Customer {
  id: string
  code: string
  name: string
  contactName: string
  email: string
  phone: string
  city: string
  segment: string
  paymentTermsDays: number
  isActive: boolean
  orderCount: number
  lifetimeValue: number
  outstanding: number
  createdAt: string
}

export interface OrderLine {
  productId: string
  sku: string
  productName: string
  quantity: number
  unitPrice: number
  lineTotal: number
}

export interface SalesOrder {
  id: string
  number: string
  customerId: string
  customerName: string
  warehouseId: string
  warehouseCode: string
  status: 'Draft' | 'Confirmed' | 'Dispatched' | 'Invoiced' | 'Cancelled'
  orderedAt: string
  confirmedAt: string | null
  dispatchedAt: string | null
  notes: string | null
  total: number
  lineCount: number
  invoiceId: string | null
  invoiceNumber: string | null
  lines: OrderLine[]
}

export interface StatusCount {
  status: string
  count: number
  value: number
}

export interface Invoice {
  id: string
  number: string
  customerId: string
  customerName: string
  salesOrderId: string | null
  orderNumber: string | null
  status: 'Draft' | 'Issued' | 'Paid' | 'Void'
  issuedAt: string
  dueAt: string
  paidAt: string | null
  subtotal: number
  tax: number
  total: number
  overdue: boolean
  lines: { sku: string; description: string; quantity: number; unitPrice: number; lineTotal: number }[]
}

export interface AuditEntry {
  id: string
  actor: string
  action: string
  entity: string
  entityRef: string
  detail: string
  createdAt: string
}

export interface Dashboard {
  kpis: {
    revenueThisMonth: number
    revenueLastMonth: number
    revenueChangePct: number
    ordersThisMonth: number
    ordersLastMonth: number
    openOrderValue: number
    outstandingReceivables: number
    overdueReceivables: number
    inventoryValue: number
    lowStockCount: number
    activeCustomers: number
  }
  monthly: { month: string; revenue: number; orders: number }[]
  warehouses: { code: string; name: string; onHandUnits: number; capacityUnits: number; utilization: number; stockValue: number }[]
  lowStock: { balanceId: string; sku: string; productName: string; warehouseCode: string; available: number; reorderPoint: number; suggestedReorder: number; supplier: string | null }[]
  topProducts: { sku: string; name: string; unitsSold: number; revenue: number; turnover: number }[]
  categories: { category: string; stockValue: number; units: number }[]
  activity: { actor: string; action: string; entity: string; entityRef: string; detail: string; createdAt: string }[]
  pipeline: StatusCount[]
}

export interface Webhook {
  id: string
  name: string
  targetUrl: string
  events: string
  isActive: boolean
  createdAt: string
  deliveries: number
  lastDeliveryAt: string | null
}

export interface Delivery {
  id: string
  subscription: string
  eventName: string
  status: string
  responseCode: number | null
  attempts: number
  error: string | null
  createdAt: string
}

export interface ModuleInfo {
  key: string
  name: string
  description: string
  enabled: boolean
}

const ACCESS = 'ops.access'
const REFRESH = 'ops.refresh'
const USER = 'ops.user'

export const session = {
  get access() { return localStorage.getItem(ACCESS) },
  get refresh() { return localStorage.getItem(REFRESH) },
  get user(): User | null {
    const raw = localStorage.getItem(USER)
    return raw ? (JSON.parse(raw) as User) : null
  },
  save(auth: AuthResponse) {
    localStorage.setItem(ACCESS, auth.accessToken)
    localStorage.setItem(REFRESH, auth.refreshToken)
    localStorage.setItem(USER, JSON.stringify(auth.user))
  },
  clear() {
    localStorage.removeItem(ACCESS)
    localStorage.removeItem(REFRESH)
    localStorage.removeItem(USER)
  },
}

export class ApiError extends Error {
  status: number
  constructor(status: number, message: string) {
    super(message)
    this.status = status
  }
}

let refreshing: Promise<boolean> | null = null

async function tryRefresh(): Promise<boolean> {
  const token = session.refresh
  if (!token) return false
  refreshing ??= fetch('/api/auth/refresh', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ refreshToken: token }),
  })
    .then(async (res) => {
      if (!res.ok) return false
      session.save((await res.json()) as AuthResponse)
      return true
    })
    .finally(() => { refreshing = null })
  return refreshing
}

export async function api<T>(path: string, init: RequestInit = {}, retry = true): Promise<T> {
  const headers = new Headers(init.headers)
  if (init.body) headers.set('Content-Type', 'application/json')
  if (session.access) headers.set('Authorization', `Bearer ${session.access}`)

  const res = await fetch(path, { ...init, headers })
  if (res.status === 401 && retry && session.refresh && !path.startsWith('/api/auth/login')) {
    if (await tryRefresh()) return api<T>(path, init, false)
    session.clear()
    window.location.href = '/login'
  }
  if (!res.ok) {
    let message = res.statusText
    try {
      const problem = await res.json()
      message = problem.detail ?? problem.title ?? message
    } catch { /* empty body */ }
    throw new ApiError(res.status, message)
  }
  if (res.status === 204) return undefined as T
  return (await res.json()) as T
}

export function qs(params: Record<string, string | number | boolean | undefined | null>) {
  const search = new URLSearchParams()
  for (const [k, v] of Object.entries(params)) {
    if (v !== undefined && v !== null && v !== '') search.set(k, String(v))
  }
  const s = search.toString()
  return s ? `?${s}` : ''
}

export async function login(email: string, password: string) {
  const auth = await api<AuthResponse>('/api/auth/login', { method: 'POST', body: JSON.stringify({ email, password }) })
  session.save(auth)
  return auth
}

export async function logout() {
  const token = session.refresh
  if (token) {
    try { await api('/api/auth/logout', { method: 'POST', body: JSON.stringify({ refreshToken: token }) }) } catch { /* ignore */ }
  }
  session.clear()
}
