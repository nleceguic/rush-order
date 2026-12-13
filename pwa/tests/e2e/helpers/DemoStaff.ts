import type { APIRequestContext } from '@playwright/test'

interface Envelope<T> {
  data: T
}

interface StaffMember {
  userId: string
  role:   string
}

export interface StaffTable {
  id:     string
  name:   string
  status: string
  qrCode: string
}

export interface TableBill {
  rounds:     number
  total:      number
  paid:       number
  reserved:   number
  remaining:  number
  isSettled:  boolean
  splitMode:  string | null
  splitParts: number | null
}

/**
 * The staff side of a visit to the public demo, signed in as its desktop terminal does: the
 * terminal token the release installers carry, then a staff member's PIN. Every seeded member
 * uses 1234, and the demo is reset every night.
 */
export class DemoStaff {
  private readonly request: APIRequestContext
  private readonly baseUrl: string
  private readonly terminalToken: string
  private readonly tokens = new Map<string, string>()

  constructor(request: APIRequestContext, baseUrl: string, terminalToken: string) {
    this.request       = request
    this.baseUrl       = baseUrl
    this.terminalToken = terminalToken
  }

  private async signIn(role: 'Waiter' | 'Kitchen'): Promise<string> {
    const cached = this.tokens.get(role)
    if (cached !== undefined) return cached

    const headers = { 'X-Terminal-Token': this.terminalToken }
    const staff = await this.request.get(`${this.baseUrl}/api/v1/auth/terminal/staff`, { headers })
    if (!staff.ok()) throw new Error(`Listing the terminal's staff failed (${staff.status()})`)
    const member = (await staff.json() as Envelope<StaffMember[]>).data.find((m) => m.role === role)
    if (member === undefined) throw new Error(`The demo terminal has no ${role}`)

    const res = await this.request.post(`${this.baseUrl}/api/v1/auth/pin-login`, {
      headers,
      data: { userId: member.userId, pin: '1234' },
    })
    if (!res.ok()) throw new Error(`PIN login as ${role} failed (${res.status()}): ${await res.text()}`)
    const token = (await res.json() as Envelope<{ accessToken: string }>).data.accessToken
    this.tokens.set(role, token)
    return token
  }

  private async send<T>(role: 'Waiter' | 'Kitchen', method: 'GET' | 'POST' | 'PATCH', path: string, data?: unknown): Promise<T> {
    const res = await this.request.fetch(`${this.baseUrl}/api/v1${path}`, {
      method,
      headers: { Authorization: `Bearer ${await this.signIn(role)}` },
      data,
    })
    if (!res.ok()) throw new Error(`${method} ${path} failed (${res.status()}): ${await res.text()}`)
    if (res.status() === 204) return undefined as T
    return (await res.json() as Envelope<T>).data
  }

  async table(name: string): Promise<StaffTable> {
    const [restaurant] = await this.send<Array<{ id: string }>>('Waiter', 'GET', '/restaurants')
    const tables = await this.send<StaffTable[]>('Waiter', 'GET', `/tables?restaurantId=${restaurant.id}`)
    const table = tables.find((t) => t.name === name)
    if (table === undefined) throw new Error(`The demo restaurant has no table called ${name}`)
    return table
  }

  bill(tableId: string): Promise<TableBill> {
    return this.send('Waiter', 'GET', `/tables/${tableId}/bill`)
  }

  /** Whether the staff's floor plan shows the table asking for the bill. */
  async billRequested(tableId: string): Promise<boolean> {
    return (await this.send<{ billRequested: boolean }>('Waiter', 'GET', `/tables/${tableId}/summary`)).billRequested
  }

  order(orderId: string): Promise<{ status: string; notes: string | null }> {
    return this.send('Kitchen', 'GET', `/orders/${orderId}`)
  }

  /** Moves an order through the kitchen one allowed step at a time, as the kitchen screen does. */
  async advanceOrder(orderId: string, to: 'Confirmed' | 'Preparing' | 'Ready' | 'Served'): Promise<void> {
    const steps = ['Pending', 'Confirmed', 'Preparing', 'Ready', 'Served']
    const from  = steps.indexOf((await this.order(orderId)).status)
    for (const status of steps.slice(from + 1, steps.indexOf(to) + 1)) {
      await this.send('Kitchen', 'PATCH', `/orders/${orderId}/status`, { status, note: null })
    }
  }

  /**
   * Leaves the table as a new guest should find it: a bill another visitor left half paid is
   * settled at the till, and a table waiting to be cleaned is marked clean, as the staff would.
   */
  async makeReady(table: StaffTable): Promise<void> {
    const bill = await this.bill(table.id)
    if (bill.reserved > 0) throw new Error(`${table.name} has a card payment in progress; try again in a few minutes`)
    if (!bill.isSettled && (bill.paid > 0 || bill.splitMode !== null)) await this.settleAtTill(table.id)

    const { status } = await this.table(table.name)
    if (status === 'Cleaning') await this.send('Waiter', 'POST', `/tables/${table.id}/clean`)
    else if (status !== 'Free' && status !== 'Occupied') throw new Error(`${table.name} is ${status} and takes no orders`)
  }

  private async settleAtTill(tableId: string): Promise<void> {
    for (let attempt = 0; attempt < 10; attempt++) {
      const bill = await this.bill(tableId)
      if (bill.isSettled || bill.rounds === 0) return
      const mode = bill.splitMode ?? 'Full'
      const res = await this.request.post(`${this.baseUrl}/api/v1/tables/${tableId}/bill/till-payments`, {
        headers: { Authorization: `Bearer ${await this.signIn('Waiter')}` },
        data: {
          requestId:      crypto.randomUUID(),
          mode,
          splitParts:     mode === 'Equal' ? bill.splitParts : null,
          orderItemIds:   null,
          tipAmount:      0,
          // An equal share is less than what remains; the refusal says how much it is.
          expectedAmount: await this.quote(tableId, mode, bill),
          method:         'Cash',
        },
      })
      if (!res.ok()) throw new Error(`Settling the bill at the till failed (${res.status()}): ${await res.text()}`)
    }
    throw new Error('The bill was still open after ten payments at the till')
  }

  private async quote(tableId: string, mode: string, bill: TableBill): Promise<number> {
    if (mode !== 'Equal') return bill.remaining
    const probe = await this.request.post(`${this.baseUrl}/api/v1/tables/${tableId}/bill/till-payments`, {
      headers: { Authorization: `Bearer ${await this.signIn('Waiter')}` },
      data: { requestId: crypto.randomUUID(), mode, splitParts: bill.splitParts, orderItemIds: null, tipAmount: 0, expectedAmount: 0, method: 'Cash' },
    })
    const now = /amount is now (\d+(?:\.\d+)?)/.exec(await probe.text())
    if (now === null) throw new Error('Could not read the amount of an equal share')
    return Number(now[1])
  }
}
