import type { APIRequestContext } from '@playwright/test'

export const OWNER_EMAIL   = 'owner@demo.com'
// Deployed environments seed the demo staff with their own password.
export const DEMO_PASSWORD = process.env.DEMO_PASSWORD ?? 'Demo1234!'

export interface DemoTable {
  id:     string
  name:   string
  qrCode: string
}

export interface OrderItem {
  productId: string
  quantity:  number
}

interface Envelope<T> {
  data: T
}

interface RestaurantDto {
  id:       string
  settings: Record<string, unknown>
}

/**
 * Staff-side calls the guest journeys need around them: moving an order through the kitchen,
 * finding a table, putting a round on a table's bill. Everything goes through the real API.
 */
export class RestaurantApiHelper {
  private readonly request: APIRequestContext
  readonly baseUrl: string
  private token: string | null = null

  constructor(request: APIRequestContext, baseUrl?: string) {
    this.request = request
    this.baseUrl = baseUrl ?? (process.env.API_BASE_URL ?? 'http://localhost:5143')
  }

  private async send<T>(method: 'GET' | 'POST' | 'PATCH', path: string, data?: unknown): Promise<T> {
    const res = await this.request.fetch(`${this.baseUrl}/api/v1${path}`, {
      method,
      headers: { Authorization: `Bearer ${await this.login()}` },
      data,
    })
    if (!res.ok()) throw new Error(`${method} ${path} failed (${res.status()}): ${await res.text()}`)
    if (res.status() === 204) return undefined as T
    return (await res.json() as Envelope<T>).data
  }

  async login(): Promise<string> {
    if (this.token !== null) return this.token
    const res = await this.request.post(`${this.baseUrl}/api/v1/auth/login`, {
      data: { email: OWNER_EMAIL, password: DEMO_PASSWORD },
    })
    if (!res.ok()) throw new Error(`Login failed (${res.status()}): ${await res.text()}`)
    this.token = (await res.json() as Envelope<{ accessToken: string }>).data.accessToken
    return this.token
  }

  async restaurant(): Promise<RestaurantDto> {
    const restaurants = await this.send<RestaurantDto[]>('GET', '/restaurants')
    if (restaurants.length === 0) throw new Error('The demo tenant has no restaurant')
    return restaurants[0]
  }

  /** Keeps the kitchen open all day, so a run at any hour can send orders. */
  async openKitchenAllDay(): Promise<void> {
    const { id, settings } = await this.restaurant()
    await this.send('PATCH', `/restaurants/${id}/settings`, {
      ...settings,
      kitchenOpeningTime: '00:00',
      kitchenClosingTime: '23:59',
    })
  }

  async table(name: string): Promise<DemoTable> {
    const { id } = await this.restaurant()
    const tables = await this.send<DemoTable[]>('GET', `/tables?restaurantId=${id}`)
    const table = tables.find((t) => t.name === name)
    if (table === undefined) throw new Error(`The demo restaurant has no table called ${name}`)
    return table
  }

  async firstAvailableProduct(qrCode: string): Promise<{ id: string; name: string }> {
    const res = await this.request.get(`${this.baseUrl}/api/v1/menu/public/${qrCode}?locale=es`)
    if (!res.ok()) throw new Error(`Get menu failed (${res.status()}): ${await res.text()}`)
    const menu = (await res.json() as Envelope<{
      categories: Array<{ products: Array<{ id: string; name: string; isAvailable: boolean; optionGroups?: unknown[] }> }>
    }>).data
    const product = menu.categories
      .flatMap((c) => c.products)
      .find((p) => p.isAvailable && (p.optionGroups ?? []).length === 0)
    if (product === undefined) throw new Error('No dish on the menu can be ordered without choosing options')
    return product
  }

  /** Puts a round on the table's bill as a waiter would. */
  async createOrder(tableId: string, items: OrderItem[]): Promise<string> {
    const order = await this.send<{ orderId: string }>('POST', '/orders', {
      tableId,
      customerId: null,
      items:      items.map((i) => ({ productId: i.productId, quantity: i.quantity, notes: null, modifiers: [] })),
      notes:      null,
      source:     'QR',
    })
    return order.orderId
  }

  async updateOrderStatus(orderId: string, status: string): Promise<void> {
    await this.send('PATCH', `/orders/${orderId}/status`, { status, note: null })
  }

  /** Walks an order through the kitchen from where it is now, one allowed step at a time. */
  async advanceOrder(orderId: string, to: 'Confirmed' | 'Preparing' | 'Ready' | 'Served'): Promise<void> {
    const steps = ['Pending', 'Confirmed', 'Preparing', 'Ready', 'Served']
    const from  = steps.indexOf((await this.order(orderId)).status)
    for (const step of steps.slice(from + 1, steps.indexOf(to) + 1)) await this.updateOrderStatus(orderId, step)
  }

  async order(orderId: string): Promise<{ status: string; total: number; paidAt?: string | null }> {
    return this.send('GET', `/orders/${orderId}`)
  }

  /**
   * Whether the API holds a real Stripe test key. Development settings ship a placeholder, and
   * a card payment cannot go through without a key and the webhook forwarded to the API.
   */
  async stripeConfigured(): Promise<boolean> {
    const res = await this.request.get(`${this.baseUrl}/api/v1/payments/config`)
    if (!res.ok()) return false
    const key = (await res.json() as Envelope<{ publishableKey: string }>).data.publishableKey
    return /^pk_test_[A-Za-z0-9]+$/.test(key)
  }

  /** Returns true if the API is reachable. Tests use this to skip when the backend is down. */
  async isHealthy(): Promise<boolean> {
    try {
      const res = await this.request.get(`${this.baseUrl}/health`, { timeout: 5_000 })
      return res.ok()
    } catch {
      return false
    }
  }
}
