import { describe, it, expect, vi, beforeEach } from 'vitest'
import { act, fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { RouterProvider, createMemoryRouter } from 'react-router-dom'
import TableLayout from './TableLayout'
import QrMenuPage from './QrMenuPage'
import { useCartStore } from '@shared/store/cartStore'
import { useMenuFiltersStore } from './store/menuFiltersStore'
import type { MenuCategory, QRData } from './types'

const { get, post, hub } = vi.hoisted(() => ({
  get:  vi.fn(),
  post: vi.fn(),
  hub:  { handlers: new Map<string, (...args: unknown[]) => void>(), invoke: vi.fn() },
}))
vi.mock('@shared/api/axios', () => ({ apiClient: { get, post } }))
vi.mock('@microsoft/signalr', () => {
  const connection = {
    on:            (name: string, fn: (...args: unknown[]) => void) => { hub.handlers.set(name, fn) },
    onreconnected: () => undefined,
    start:         () => Promise.resolve(),
    stop:          () => Promise.resolve(),
    invoke:        hub.invoke,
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
  availableLocales: ['es'], sessionToken: 'session', sessionExpiresAt: new Date(Date.now() + 60 * 60_000).toISOString(),
}

const MENU: { categories: MenuCategory[] } = {
  categories: [
    {
      id: 'starters', name: 'Entrantes', displayOrder: 0,
      products: [
        { id: 'croq', name: 'Croquetas de jamón ibérico', price: 8.5, isAvailable: true, tags: ['popular'], allergens: ['gluten', 'leche'] },
        { id: 'gaz',  name: 'Gazpacho andaluz', price: 5.5, isAvailable: true, tags: ['vegan', 'glutenFree'], allergens: [] },
        { id: 'brav', name: 'Patatas bravas', price: 5.5, isAvailable: false, tags: [], allergens: ['huevo'] },
      ],
    },
    {
      id: 'desserts', name: 'Postres', displayOrder: 1,
      products: [{ id: 'flan', name: 'Flan', price: 4, isAvailable: true, tags: [], allergens: ['huevo', 'leche'] }],
    },
  ],
}

function renderMenu() {
  get.mockImplementation((url: string) => {
    if (url.startsWith('/v1/qr/')) return Promise.resolve({ data: QR })
    if (url.startsWith('/v1/menu/public/')) return Promise.resolve({ data: structuredClone(MENU) })
    return Promise.resolve({ data: [] })
  })
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  const router = createMemoryRouter(
    [{ path: '/menu/:qrToken', element: <TableLayout />, children: [{ path: 'order', element: <QrMenuPage /> }] }],
    { initialEntries: ['/menu/QR1/order'] },
  )
  render(<QueryClientProvider client={client}><RouterProvider router={router} /></QueryClientProvider>)
}

const card = (name: string) => screen.getByText(name).closest('article') as HTMLElement

describe('QrMenuPage', () => {
  beforeEach(() => {
    get.mockReset()
    hub.handlers.clear()
    hub.invoke.mockReset()
    useCartStore.setState({ items: [] })
    useMenuFiltersStore.setState({ diets: [], excludedAllergens: [] })
  })

  it('shows the header, the category chips and every dish', async () => {
    renderMenu()

    expect(await screen.findByRole('heading', { name: 'El Rincón del Chef' })).toBeInTheDocument()
    expect(screen.getByText('Mesa 4')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Iniciar sesión' })).toBeInTheDocument()
    const chips = within(screen.getByRole('navigation', { name: 'Categorías' })).getAllByRole('button')
    expect(chips.map((c) => c.textContent)).toEqual(['Entrantes', 'Postres'])
    // jsdom lays nothing out, so which section is under the header is left to the browser tests.
    expect(chips.filter((c) => c.getAttribute('aria-pressed') === 'true')).toHaveLength(1)
    expect(within(card('Croquetas de jamón ibérico')).getByText('Lo más pedido')).toBeInTheDocument()
  })

  it('shows a sold-out dish without a way to add it', async () => {
    renderMenu()
    await screen.findByText('Patatas bravas')

    const bravas = card('Patatas bravas')
    expect(within(bravas).getByText('Agotado')).toBeInTheDocument()
    expect(within(bravas).queryByRole('button', { name: /Añadir/ })).not.toBeInTheDocument()
  })

  it('turns the add button into the quantity and shows the order bar', async () => {
    renderMenu()
    await screen.findByText('Gazpacho andaluz')

    await userEvent.click(screen.getByRole('button', { name: 'Añadir Gazpacho andaluz' }))
    await userEvent.click(screen.getByRole('button', { name: /Añadir otra unidad de Gazpacho andaluz/ }))

    expect(within(card('Gazpacho andaluz')).getByRole('button', { name: /2 en el pedido/ })).toHaveTextContent('2')
    expect(screen.getByRole('button', { name: /^Ver pedido: 2 platos/ })).toBeInTheDocument()
  })

  it('filters by diet and by excluded allergens', async () => {
    renderMenu()
    await screen.findByText('Flan')

    await userEvent.click(screen.getByRole('button', { name: 'Vegano' }))
    expect(screen.queryByText('Croquetas de jamón ibérico')).not.toBeInTheDocument()
    expect(screen.getByText('Gazpacho andaluz')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Vegano' }))

    await userEvent.click(screen.getByRole('button', { name: 'Ocultar alérgenos…' }))
    // The sheet's drag handling needs pointer capture, which jsdom lacks: click without pointer events.
    fireEvent.click(await screen.findByRole('checkbox', { name: 'Leche' }))
    fireEvent.click(screen.getByRole('button', { name: 'Ver 2 platos' }))
    expect(screen.queryByText('Croquetas de jamón ibérico')).not.toBeInTheDocument()
    expect(screen.queryByText('Flan')).not.toBeInTheDocument()
    expect(await screen.findByRole('button', { name: 'Sin 1 alérgeno' })).toHaveAttribute('aria-pressed', 'true')
    expect(useMenuFiltersStore.getState().excludedAllergens).toEqual(['dairy'])
  })

  it('takes a dish off sale as soon as the kitchen sells it out', async () => {
    renderMenu()
    await screen.findByText('Gazpacho andaluz')
    await vi.waitFor(() => expect(hub.invoke).toHaveBeenCalledWith('JoinMenuAsync'))

    act(() => hub.handlers.get('ProductAvailabilityChanged')?.('gaz', false))

    const gazpacho = card('Gazpacho andaluz')
    expect(await within(gazpacho).findByText('Agotado')).toBeInTheDocument()
    expect(within(gazpacho).queryByRole('button', { name: /Añadir/ })).not.toBeInTheDocument()
  })
})
