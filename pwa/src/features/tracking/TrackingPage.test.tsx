import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { act, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { RouterProvider, createMemoryRouter } from 'react-router-dom'
import TableLayout from '@features/menu/TableLayout'
import { ToastContainer } from '@shared/components/Toast'
import { useTableSessionStore } from '@shared/store/tableSessionStore'
import type { QRData } from '@features/menu/types'
import TrackingPage from './TrackingPage'
import type { Tracking } from './utils/status'

const { get, post, hub } = vi.hoisted(() => ({
  get:  vi.fn(),
  post: vi.fn(),
  hub:  {
    handlers:    new Map<string, (...args: unknown[]) => void>(),
    reconnected: undefined as (() => void) | undefined,
    invoke:      vi.fn(() => Promise.resolve()),
  },
}))
vi.mock('@shared/api/axios', () => ({ apiClient: { get, post, put: vi.fn(), delete: vi.fn() } }))
vi.mock('@microsoft/signalr', () => {
  const connection = {
    state:          'Disconnected',
    on:             (name: string, handler: (...args: unknown[]) => void) => { hub.handlers.set(name, handler) },
    onreconnecting: () => undefined,
    onreconnected:  (cb: () => void) => { hub.reconnected = cb },
    onclose:        () => undefined,
    start:          () => Promise.resolve(),
    stop:           () => Promise.resolve(),
    invoke:         hub.invoke,
  }
  class HubConnectionBuilder {
    withUrl()                { return this }
    withAutomaticReconnect() { return this }
    configureLogging()       { return this }
    build()                  { return connection }
  }
  return { HubConnectionBuilder, LogLevel: { Warning: 3 }, HubConnectionState: { Disconnected: 'Disconnected' } }
})

const QR: QRData = {
  restaurantId: 'r1', tableId: 't1', name: 'Mesa 4', restaurantName: 'El Rincón del Chef',
  description: null, timezone: 'Europe/Madrid', kitchenOpensAt: '00:00', kitchenClosesAt: '00:00',
  availableLocales: ['es'], vatRate: 0.1, onlinePaymentEnabled: false, upsellingEnabled: true,
  sessionToken: 'session', sessionExpiresAt: new Date(Date.now() + 60 * 60_000).toISOString(),
}

const minutesFromNow = (m: number) => new Date(Date.now() + m * 60_000).toISOString()

function tracking(overrides: Partial<Tracking> = {}): Tracking {
  return {
    id: 'o1', orderNumber: '#2026-0851', tableId: 't1', tableName: 'Mesa 4',
    status: 'Preparing', createdAt: minutesFromNow(-3), estimatedReadyAt: minutesFromNow(11.5),
    history: [
      { status: 'Pending',   changedAt: minutesFromNow(-3) },
      { status: 'Preparing', changedAt: minutesFromNow(-2) },
    ],
    ...overrides,
  }
}

const ROUNDS = [
  { id: 'o0', orderNumber: '#2026-0850', status: 'Served', total: 7, createdAt: '', items: [
    { id: 'i0', name: 'Caña', quantity: 2, modifiers: [], lineTotal: 5 },
  ] },
  { id: 'o1', orderNumber: '#2026-0851', status: 'Preparing', total: 21, createdAt: '', items: [
    { id: 'i1', name: 'Croquetas de jamón ibérico', quantity: 1, modifiers: [], lineTotal: 8.5 },
    { id: 'i2', name: 'Pan con tomate', quantity: 2, modifiers: [], lineTotal: 7 },
  ] },
]

let current: Tracking

function renderTracking(
  initial: Tracking,
  requests: unknown[] = [],
  answerTracking: () => Promise<unknown> = () => Promise.resolve({ data: structuredClone(current) }),
) {
  current = initial
  get.mockImplementation((url: string) => {
    if (url.startsWith('/v1/qr/')) return Promise.resolve({ data: QR })
    if (url === '/v1/orders/o1/tracking') return answerTracking()
    if (url === '/v1/tables/t1/orders/active') return Promise.resolve({ data: ROUNDS })
    if (url === '/v1/tables/t1/service-requests') return Promise.resolve({ data: requests })
    if (url === '/v1/web-push/public-key') return Promise.reject(new Error('not in this test'))
    return Promise.resolve({ data: [] })
  })
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  const router = createMemoryRouter(
    [{
      path: '/menu/:qrToken', element: <TableLayout />,
      children: [
        { path: 'order', element: <p>Carta</p> },
        { path: 'orders/:orderId', element: <TrackingPage /> },
        { path: 'bill', element: <p>Cuenta</p> },
      ],
    }],
    { initialEntries: ['/menu/QR1/orders/o1'] },
  )
  render(
    <QueryClientProvider client={client}>
      <RouterProvider router={router} />
      <ToastContainer />
    </QueryClientProvider>,
  )
  return router
}

beforeEach(() => {
  get.mockReset()
  post.mockReset()
  hub.handlers.clear()
  hub.reconnected = undefined
  sessionStorage.clear()
  useTableSessionStore.setState({ qrCode: null, token: null, expiresAt: null, endedBy: null })
})

afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

describe('TrackingPage', () => {
  it('shows the order, the table, the kitchen step and the estimate from the API', async () => {
    renderTracking(tracking())

    expect(await screen.findByRole('heading', { level: 1, name: 'Listo en unos 12 minutos' })).toBeInTheDocument()
    expect(screen.getByText('Pedido #0851 · Mesa 4')).toBeInTheDocument()
    expect(screen.getByText('Te avisamos en cuanto salga de cocina.')).toBeInTheDocument()
    expect(screen.getByRole('img', { name: 'Paso 2 de 4' })).toBeInTheDocument()

    const steps = screen.getAllByRole('listitem').filter((li) => li.closest('ol') !== null)
    expect(steps.map((s) => s.textContent)).toEqual([
      expect.stringContaining('Recibido, hecho'),
      expect.stringContaining('En cocina, ahora'),
      expect.stringContaining('Listo para servir, pendiente'),
      expect.stringContaining('En tu mesa, pendiente'),
    ])
    expect(steps[1]).toHaveAttribute('aria-current', 'step')
  })

  it('says the state without minutes when the kitchen gave no estimate', async () => {
    renderTracking(tracking({ estimatedReadyAt: null }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Tu pedido está en cocina' })).toBeInTheDocument()
    expect(screen.queryByText(/minutos/)).not.toBeInTheDocument()
  })

  it('moves on when the table hears the order changed, and reads everything again on reconnecting', async () => {
    renderTracking(tracking())
    await screen.findByRole('heading', { level: 1, name: 'Listo en unos 12 minutos' })
    await waitFor(() => expect(hub.invoke).toHaveBeenCalledWith('JoinTableAsync'))

    act(() => {
      hub.handlers.get('OrderStatusChanged')?.({
        orderId: 'o1', status: 'Ready', changedAt: new Date().toISOString(), estimatedReadyAt: null,
      })
    })
    expect(await screen.findByRole('heading', { level: 1, name: '¡Tu pedido está listo!' })).toBeInTheDocument()
    expect(screen.queryByRole('switch')).not.toBeInTheDocument()

    // Served while the connection was down: only the full read after reconnecting knows.
    current = tracking({ status: 'Served', history: [...current.history,
      { status: 'Ready', changedAt: minutesFromNow(-1) }, { status: 'Served', changedAt: new Date().toISOString() }] })
    const reads = get.mock.calls.filter(([url]) => url === '/v1/orders/o1/tracking').length
    act(() => { hub.reconnected?.() })

    expect(await screen.findByRole('heading', { level: 1, name: 'Ya está en tu mesa' })).toBeInTheDocument()
    expect(get.mock.calls.filter(([url]) => url === '/v1/orders/o1/tracking').length).toBeGreaterThan(reads)
  })

  it('asks for a rating once the order is served, never before', async () => {
    renderTracking(tracking())
    await screen.findByRole('heading', { level: 1, name: 'Listo en unos 12 minutos' })
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()

    act(() => {
      hub.handlers.get('OrderStatusChanged')?.({
        orderId: 'o1', status: 'Served', changedAt: new Date().toISOString(), estimatedReadyAt: null,
      })
    })
    expect(await screen.findByRole('dialog', { name: '¿Cómo fue tu experiencia?' })).toBeInTheDocument()
  })

  it('folds every round of the table into the summary', async () => {
    const user = userEvent.setup()
    renderTracking(tracking())

    const summary = await screen.findByText('5 platos')
    await user.click(summary)
    const details = summary.closest('details')!
    expect(within(details).getByText('Ronda 1 · #0850')).toBeInTheDocument()
    expect(within(details).getByText('2× Pan con tomate')).toBeInTheDocument()
    expect(within(details).getByText('28,00 €')).toBeInTheDocument()
  })

  it('shows that the waiter was called and that someone is coming', async () => {
    renderTracking(tracking(), [{ id: 'r1', tableId: 't1', type: 'CallWaiter', status: 'Pending', createdAt: '' }])

    expect(await screen.findByRole('button', { name: 'Camarero avisado' })).toBeDisabled()
    act(() => {
      hub.handlers.get('ServiceRequestUpdated')?.({ id: 'r1', tableId: 't1', type: 'CallWaiter', status: 'Acknowledged', createdAt: '' })
    })
    expect(await screen.findByRole('button', { name: 'Camarero en camino' })).toBeDisabled()
  })

  it('explains how to install the app on an iPhone instead of offering a switch that cannot work', async () => {
    vi.stubGlobal('matchMedia', () => ({ matches: false }))
    vi.spyOn(navigator, 'userAgent', 'get').mockReturnValue('Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X)')
    renderTracking(tracking())

    expect(await screen.findByText(/añades Rush Order a la pantalla de inicio/)).toBeInTheDocument()
    expect(screen.queryByRole('switch')).not.toBeInTheDocument()
  })

  it('says when this browser cannot show alerts instead of failing silently', async () => {
    renderTracking(tracking())

    expect(await screen.findByText(/Este navegador no permite avisos/)).toBeInTheDocument()
    expect(screen.queryByRole('switch')).not.toBeInTheDocument()
  })

  it('tells the staff the table wants the bill and leads to it', async () => {
    const user = userEvent.setup()
    post.mockResolvedValue({ data: { id: 'r2', tableId: 't1', type: 'RequestBill', status: 'Pending', createdAt: '' } })
    const router = renderTracking(tracking())

    await user.click(await screen.findByRole('button', { name: 'Pedir la cuenta' }))
    expect(post).toHaveBeenCalledWith('/v1/service-requests', { tableId: 't1', type: 'RequestBill' })
    expect(router.state.location.pathname).toBe('/menu/QR1/bill')
  })

  it('still leads to the bill when the staff cannot be told, and says so', async () => {
    const user = userEvent.setup()
    post.mockRejectedValue(new Error('offline'))
    const router = renderTracking(tracking())

    await user.click(await screen.findByRole('button', { name: 'Pedir la cuenta' }))
    expect(router.state.location.pathname).toBe('/menu/QR1/bill')
    expect(await screen.findByText('No hemos podido avisar de que queréis la cuenta. Puedes pagar desde aquí o llamar al camarero.')).toBeInTheDocument()
  })
})

describe('TrackingPage while loading and when the order cannot be read', () => {
  const failure = (status?: number) => () =>
    Promise.reject(Object.assign(new Error('failed'), { isAxiosError: true, ...(status !== undefined ? { response: { status } } : {}) }))

  it('says it is loading while the order is on its way', async () => {
    renderTracking(tracking(), [], () => new Promise(() => undefined))
    expect(await screen.findByRole('status', { name: 'Cargando…' })).toBeInTheDocument()
  })

  it('says the order could not load and reads it again on retry', async () => {
    let answer: () => Promise<unknown> = failure()
    renderTracking(tracking(), [], () => answer())
    expect(await screen.findByRole('alert')).toHaveTextContent('No hemos podido cargar tu pedido.')

    answer = () => Promise.resolve({ data: tracking() })
    await userEvent.click(screen.getByRole('button', { name: 'Reintentar' }))
    expect(await screen.findByText('Pedido #0851 · Mesa 4')).toBeInTheDocument()
  })

  it('sends the guest back to the menu when the order is not from this table', async () => {
    renderTracking(tracking(), [], failure(404))
    expect(await screen.findByRole('alert')).toHaveTextContent('Este pedido no es de tu mesa o ya no existe.')
    expect(screen.getByRole('link', { name: 'Volver a la carta' })).toHaveAttribute('href', '/menu/QR1/order')
  })
})
