import { beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { AxiosError, AxiosHeaders } from 'axios'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { RouterProvider, createMemoryRouter } from 'react-router-dom'
import TableLayout from '@features/menu/TableLayout'
import { ToastContainer } from '@shared/components/Toast'
import { useAuthStore, type AuthUser } from '@shared/store/authStore'
import { useCartStore } from '@shared/store/cartStore'
import { useTableSessionStore } from '@shared/store/tableSessionStore'
import type { CartItem } from '@shared/types'
import type { MenuCategory, QRData } from '@features/menu/types'
import CartPage from './CartPage'

const { get, post } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn() }))
vi.mock('@shared/api/axios', () => ({ apiClient: { get, post } }))
vi.mock('@microsoft/signalr', () => {
  const connection = {
    on:            () => undefined,
    onreconnected: () => undefined,
    start:         () => Promise.resolve(),
    stop:          () => Promise.resolve(),
    invoke:        () => Promise.resolve(),
  }
  class HubConnectionBuilder {
    withUrl()                { return this }
    withAutomaticReconnect() { return this }
    configureLogging()       { return this }
    build()                  { return connection }
  }
  return { HubConnectionBuilder, LogLevel: { Warning: 3 } }
})

const QR: QRData = {
  restaurantId: 'r1', tableId: 't1', name: 'Mesa 4', restaurantName: 'El Rincón del Chef',
  description: null, timezone: 'Europe/Madrid', kitchenOpensAt: '00:00', kitchenClosesAt: '00:00',
  availableLocales: ['es'], vatRate: 0.1, onlinePaymentEnabled: false, upsellingEnabled: true,
  sessionToken: 'session', sessionExpiresAt: new Date(Date.now() + 60 * 60_000).toISOString(),
}

const dish = (id: string, name: string, price: number, isAvailable = true) =>
  ({ id, name, price, isAvailable, tags: [], allergens: [], optionGroups: [] })

const MENU: { categories: MenuCategory[] } = {
  categories: [{
    id: 'all', name: 'Carta', displayOrder: 0,
    products: [
      dish('croq', 'Croquetas de jamón ibérico', 8.5),
      dish('gaz', 'Gazpacho andaluz', 5.5),
      dish('pan', 'Pan con tomate', 3.5),
      dish('brav', 'Patatas bravas', 5.5),
      dish('cana', 'Caña', 2.5),
      dish('flan', 'Flan', 4, false),
    ],
  }],
}

const line = (productId: string, name: string, price: number, quantity: number): CartItem =>
  ({ key: `${productId}::::`, productId, name, price, quantity, modifiers: [] })

// The order of the design: 8,50 + 5,50 + 2 × 3,50 = 21,00 €.
const MOCKUP_CART = [
  line('croq', 'Croquetas de jamón ibérico', 8.5, 1),
  line('gaz', 'Gazpacho andaluz', 5.5, 1),
  line('pan', 'Pan con tomate', 3.5, 2),
]

interface Setup {
  qr?:              Partial<QRData>
  openOrders?:      unknown[] | Error
  recommendations?: string[]
}

function renderCart({ qr = {}, openOrders = [], recommendations = [] }: Setup = {}) {
  get.mockImplementation((url: string) => {
    if (url.startsWith('/v1/qr/')) return Promise.resolve({ data: { ...QR, ...qr } })
    if (url.startsWith('/v1/menu/public/')) return Promise.resolve({ data: structuredClone(MENU) })
    if (url === '/v1/tables/t1/orders/active') {
      return openOrders instanceof Error ? Promise.reject(openOrders) : Promise.resolve({ data: openOrders })
    }
    if (url === '/v1/recommendations') {
      return Promise.resolve({
        data: {
          recommendations: recommendations.map((productId) =>
            ({ productId, name: productId, price: 1, currency: 'EUR', reason: 'Maridaje', confidenceScore: 1 })),
        },
      })
    }
    return Promise.resolve({ data: [] })
  })
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  const router = createMemoryRouter(
    [
      {
        path: '/menu/:qrToken', element: <TableLayout />,
        children: [
          { path: 'order', element: <p>Carta</p> },
          { path: 'cart', element: <CartPage /> },
          { path: 'orders/:orderId', element: <p>Seguimiento</p> },
          { path: 'bill', element: <p>Cuenta</p> },
        ],
      },
    ],
    { initialEntries: ['/menu/QR1/cart'] },
  )
  render(
    <QueryClientProvider client={client}>
      <RouterProvider router={router} />
      <ToastContainer />
    </QueryClientProvider>,
  )
  return router
}

function httpError(status?: number) {
  const response = status === undefined
    ? undefined
    : { status, statusText: '', headers: {}, config: { headers: new AxiosHeaders() }, data: {} }
  return new AxiosError('failed', undefined, undefined, undefined, response)
}

// Intl puts a no-break space before the euro sign.
const flat = (el: HTMLElement | null | undefined) => el?.textContent?.replace(/\s/g, ' ')
const row = (label: string) => flat(screen.getByText(label).parentElement)
const cta = (text: RegExp) => screen.findByRole('button', { name: text })

const user: AuthUser = {
  id: 'c1', email: 'ana@example.com', fullName: 'Ana', loyaltyPoints: 1000, loyaltyLevel: 'Silver',
  dietaryPrefs: [], favoriteRestaurantIds: [], notifyOrderReady: false, notifyPromotions: false,
}

describe('CartPage', () => {
  beforeEach(() => {
    get.mockReset()
    post.mockReset()
    post.mockResolvedValue({ data: { orderId: 'o1', orderNumber: 'R-0042', estimatedReadyAt: null } })
    useAuthStore.setState({ user: null })
    // The table session is already open, as it is when the guest comes from the menu: its cart is the one to fill.
    sessionStorage.clear()
    useTableSessionStore.getState().start('QR1', 'session', QR.sessionExpiresAt)
    useCartStore.setState({ items: structuredClone(MOCKUP_CART), notes: '', round: 1, completedOrders: [] })
  })

  it('says the order is empty and leads back to the menu, with nothing to send', async () => {
    useCartStore.setState({ items: [] })
    const router = renderCart()

    expect(await screen.findByText('Tu pedido está vacío')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /^Enviar a cocina/ })).not.toBeInTheDocument()
    await userEvent.click(screen.getByRole('link', { name: 'Ver la carta' }))
    expect(router.state.location.pathname).toBe('/menu/QR1/order')
  })

  it('shows each line with unit price and subtotal, and the breakdown of the design', async () => {
    renderCart()

    expect(await screen.findByRole('heading', { level: 1, name: 'Tu pedido' })).toBeInTheDocument()
    expect(screen.getByText('Mesa 4 · se envía directo a cocina')).toBeInTheDocument()
    expect(flat(screen.getByText('Pan con tomate').parentElement)).toContain('3,50 € · 7,00 €')
    expect(row('Base imponible')).toBe('Base imponible19,09 €')
    expect(row('IVA (10 %)')).toBe('IVA (10 %)1,91 €')
    expect(row('Total')).toBe('Total21,00 €')
    expect(await cta(/^Enviar a cocina · 21,00\s€$/)).toBeInTheDocument()
  })

  it('sends the first round as a new order with the table session and opens tracking', async () => {
    const router = renderCart()
    await userEvent.type(await screen.findByLabelText('Nota para todo el pedido'), 'Primero el gazpacho')

    await userEvent.click(await cta(/^Enviar a cocina/))

    await waitFor(() => expect(router.state.location.pathname).toBe('/menu/QR1/orders/o1'))
    expect(post).toHaveBeenCalledTimes(1)
    expect(post).toHaveBeenCalledWith('/v1/orders', {
      tableId: 't1', customerId: null, source: 'QR', notes: 'Primero el gazpacho',
      items: [
        { productId: 'croq', quantity: 1, notes: null, optionIds: [] },
        { productId: 'gaz', quantity: 1, notes: null, optionIds: [] },
        { productId: 'pan', quantity: 2, notes: null, optionIds: [] },
      ],
    })
    expect(useCartStore.getState()).toMatchObject({ items: [], notes: '', round: 2 })
    expect(useCartStore.getState().completedOrders[0]).toMatchObject({ id: 'o1', number: 'R-0042', total: 21 })
  })

  it('keeps showing what was sent until tracking opens, without flashing an empty order', async () => {
    const router = renderCart()
    let flashed = false
    const unsubscribe = useCartStore.subscribe(() => {
      if (screen.queryByText('Tu pedido está vacío') !== null) flashed = true
    })
    const observer = new MutationObserver(() => {
      if (screen.queryByText('Tu pedido está vacío') !== null) flashed = true
    })
    observer.observe(document.body, { childList: true, subtree: true })

    await userEvent.click(await cta(/^Enviar a cocina/))
    await waitFor(() => expect(router.state.location.pathname).toBe('/menu/QR1/orders/o1'))

    observer.disconnect()
    unsubscribe()
    expect(flashed).toBe(false)
  })

  it('calls it a new round when the table already has an open order, and adds another order to it', async () => {
    const router = renderCart({ openOrders: [{ id: 'o0', orderNumber: 'R-0041', status: 'Preparing', total: 12, createdAt: '' }] })

    expect(await screen.findByRole('heading', { level: 1, name: 'Nueva ronda' })).toBeInTheDocument()
    expect(screen.getByText('Mesa 4 · se suma a la cuenta de la mesa')).toBeInTheDocument()

    await userEvent.click(await cta(/^Enviar a cocina/))

    await waitFor(() => expect(router.state.location.pathname).toBe('/menu/QR1/orders/o1'))
    expect(post).toHaveBeenCalledWith('/v1/orders', expect.objectContaining({ tableId: 't1' }))
    expect(post.mock.calls.some(([url]) => String(url).includes('/items'))).toBe(false)
  })

  it('keeps the cart and says why when the order fails', async () => {
    post.mockRejectedValueOnce(httpError(422))
    const router = renderCart()

    await userEvent.click(await cta(/^Enviar a cocina/))

    expect(await screen.findByRole('alert')).toHaveTextContent('La cocina no ha aceptado el pedido')
    expect(router.state.location.pathname).toBe('/menu/QR1/cart')
    expect(useCartStore.getState().items).toHaveLength(3)
    expect(useCartStore.getState().completedOrders).toHaveLength(0)
  })

  it('tells an offline guest the order has not gone out', async () => {
    post.mockRejectedValueOnce(httpError())
    renderCart()

    await userEvent.click(await cta(/^Enviar a cocina/))

    expect(await screen.findByRole('alert')).toHaveTextContent('No hay conexión')
  })

  it('offers paying now only when the restaurant takes online payments', async () => {
    renderCart()
    await cta(/^Enviar a cocina/)

    expect(screen.getByRole('radio', { name: /Al terminar/ })).toBeChecked()
    expect(screen.queryByRole('radio', { name: /Ahora, desde el móvil/ })).not.toBeInTheDocument()
  })

  it('pays and sends when the guest pays now, then opens the bill on that order', async () => {
    const router = renderCart({ qr: { onlinePaymentEnabled: true } })

    await userEvent.click(await screen.findByRole('radio', { name: /Ahora, desde el móvil/ }))
    await userEvent.click(await cta(/^Pagar y enviar · 21,00\s€$/))

    await waitFor(() => expect(router.state.location.pathname).toBe('/menu/QR1/bill'))
    expect(router.state.location.search).toBe('?order=o1')
  })

  it('turns the minus into a cross at one unit and undoes the removal from the toast', async () => {
    renderCart()
    await userEvent.click(await screen.findByRole('button', { name: 'Quitar una de Pan con tomate' }))
    expect(useCartStore.getState().items.find((i) => i.productId === 'pan')?.quantity).toBe(1)

    await userEvent.click(screen.getByRole('button', { name: 'Quitar Croquetas de jamón ibérico del pedido' }))
    expect(screen.queryByText('Croquetas de jamón ibérico')).not.toBeInTheDocument()
    expect(row('Total')).toBe('Total9,00 €')

    const toast = await screen.findByText('Has quitado Croquetas de jamón ibérico')
    await userEvent.click(within(toast.parentElement!).getByRole('button', { name: 'Deshacer' }))

    expect(useCartStore.getState().items.map((i) => i.productId)).toEqual(['croq', 'gaz', 'pan'])
  })

  it('suggests what goes well and is not in the order yet, with a direct add', async () => {
    renderCart({ recommendations: ['croq', 'brav', 'flan', 'cana'] })

    const section = await screen.findByRole('region', { name: 'Va bien con tu pedido' })
    expect(within(section).queryByText('Croquetas de jamón ibérico')).not.toBeInTheDocument()
    expect(within(section).queryByText('Flan')).not.toBeInTheDocument()
    await userEvent.click(within(section).getByRole('button', { name: 'Añadir Patatas bravas' }))

    expect(useCartStore.getState().items.at(-1)).toMatchObject({ productId: 'brav', price: 5.5, quantity: 1 })
    expect(within(section).queryByText('Patatas bravas')).not.toBeInTheDocument()
  })

  it('leaves the suggestions out when there are none', async () => {
    renderCart()
    await cta(/^Enviar a cocina/)

    expect(screen.queryByRole('heading', { name: 'Va bien con tu pedido' })).not.toBeInTheDocument()
  })

  it('offers points only to a signed-in guest, inside the breakdown, and sends them', async () => {
    renderCart()
    await cta(/^Enviar a cocina/)
    expect(screen.queryByRole('slider', { name: 'Puntos a canjear' })).not.toBeInTheDocument()

    useAuthStore.setState({ user })
    const breakdown = await screen.findByRole('region', { name: 'Desglose' })
    await userEvent.click(within(breakdown).getByRole('button', { name: 'Usar todos los puntos disponibles' }))

    // A fifth of 21,00 € is 4,20 €, 420 points; VAT is split out of what is left to pay.
    expect(row('Descuento con puntos')).toBe('Descuento con puntos-4,20 €')
    expect(row('Base imponible')).toBe('Base imponible15,27 €')
    expect(row('Total')).toBe('Total16,80 €')
    await userEvent.click(await cta(/^Enviar a cocina · 16,80\s€$/))

    await waitFor(() => expect(post).toHaveBeenCalledWith('/v1/orders', expect.objectContaining({ redeemedPoints: 420 })))
    expect(useAuthStore.getState().user?.loyaltyPoints).toBe(580)
  })

  it('blocks sending while a dish in the order is sold out', async () => {
    useCartStore.setState({ items: [line('flan', 'Flan', 4, 1)] })
    renderCart()

    expect(await screen.findByRole('alert')).toHaveTextContent('Flan se ha agotado')
    expect(await cta(/^Enviar a cocina/)).toBeDisabled()
  })

  it('falls back to the rounds sent from this phone when the table cannot be read', async () => {
    useCartStore.setState({ completedOrders: [{ id: 'o0', number: 'R-1', round: 1, items: [], total: 5, createdAt: '' }] })
    renderCart({ openOrders: httpError(500) })

    expect(await screen.findByRole('heading', { level: 1, name: 'Nueva ronda' })).toBeInTheDocument()
  })
})
