import { describe, it, expect, vi, beforeEach } from 'vitest'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { RouterProvider, createMemoryRouter } from 'react-router-dom'
import OrderHistoryPage from './OrderHistoryPage'
import { ToastContainer } from '@shared/components/Toast'
import { useCartStore } from '@shared/store/cartStore'
import { useTableSessionStore } from '@shared/store/tableSessionStore'
import type { MenuCategory } from '@features/menu/types'

const { get } = vi.hoisted(() => ({ get: vi.fn() }))
vi.mock('@shared/api/axios', () => ({ apiClient: { get } }))

const MENU: { categories: MenuCategory[] } = {
  categories: [{
    id: 'c', name: 'Entrantes', displayOrder: 0,
    products: [{
      id: 'croq', name: 'Croquetas de jamón ibérico', price: 8.5, isAvailable: true,
      optionGroups: [{
        id: 'size', name: 'Ración', selection: 'single', required: true, maxSelections: null,
        options: [
          { id: 'half', name: 'Media ración · 6 uds', supplement: 0, isAvailable: true },
          { id: 'full', name: 'Ración · 12 uds', supplement: 7, isAvailable: true },
        ],
      }],
    }],
  }],
}

const HISTORY = [{
  id: 'o1', orderNumber: 'ORD-0042', restaurantId: 'r1', restaurantName: 'El Rincón del Chef',
  createdAt: '2026-12-01T20:15:00Z', total: 33.5, status: 'Paid',
  items: [
    { productId: 'croq', name: 'Croquetas', quantity: 2, unitPrice: 15.5, notes: 'Bien doradas',
      modifiers: ['Ración: Ración · 12 uds'], optionIds: ['full'] },
    { productId: 'pulpo', name: 'Pulpo a la gallega', quantity: 1, unitPrice: 2.5, notes: null,
      modifiers: [], optionIds: [] },
  ],
}]

function renderPage() {
  const router = createMemoryRouter([
    { path: '/profile/orders', element: <OrderHistoryPage /> },
    { path: '/menu/:qrToken/order', element: <p>carta de la mesa</p> },
  ], { initialEntries: ['/profile/orders'] })
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <RouterProvider router={router} />
      <ToastContainer />
    </QueryClientProvider>,
  )
  return router
}

beforeEach(() => {
  get.mockReset()
  useCartStore.getState().clear()
  useCartStore.setState({ restaurantId: null })
  useTableSessionStore.setState({ qrCode: null, token: null, expiresAt: null, endedBy: null })
})

describe('OrderHistoryPage', () => {
  it('says it is loading, then that there are no orders yet', async () => {
    let resolve: (value: unknown) => void = () => undefined
    get.mockReturnValueOnce(new Promise((r) => { resolve = r }))
    renderPage()

    expect(await screen.findByRole('status', { name: 'Cargando…' })).toBeInTheDocument()
    resolve({ data: [] })
    expect(await screen.findByText('Sin pedidos aún')).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('says the history could not load and retries, instead of showing an empty list', async () => {
    get.mockRejectedValueOnce(new Error('offline')).mockResolvedValueOnce({ data: HISTORY })
    renderPage()

    expect(await screen.findByRole('alert')).toHaveTextContent('No se ha podido cargar tu historial')
    expect(screen.queryByText('Sin pedidos aún')).not.toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'Intentar de nuevo' }))
    expect(await screen.findByText('ORD-0042')).toBeInTheDocument()
    expect(get).toHaveBeenCalledWith('/v1/profile/orders')
  })

  it('orders the same dishes and options again from a table of that restaurant', async () => {
    useTableSessionStore.setState({ qrCode: 'QR1', token: 'session' })
    useCartStore.getState().setRestaurantId('r1')
    get.mockImplementation((url: string) =>
      Promise.resolve({ data: url.startsWith('/v1/menu/public/QR1') ? MENU : HISTORY }))
    const router = renderPage()

    await userEvent.click(await screen.findByText('ORD-0042'))
    expect(screen.getByText('Ración: Ración · 12 uds')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: /Repetir pedido/ }))

    expect(await screen.findByText('carta de la mesa')).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/menu/QR1/order')
    expect(useCartStore.getState().items).toMatchObject([{
      productId: 'croq', name: 'Croquetas de jamón ibérico', price: 15.5, quantity: 2, notes: 'Bien doradas',
      modifiers: [{ optionId: 'full', name: 'Ración', value: 'Ración · 12 uds', price: 7 }],
    }])
    expect(screen.getByText(/No se ha añadido: Pulpo a la gallega \(ya no está en la carta\)/)).toBeInTheDocument()
  })

  it('explains why it cannot repeat without a table, or from another restaurant', async () => {
    get.mockResolvedValue({ data: HISTORY })
    renderPage()

    await userEvent.click(await screen.findByText('ORD-0042'))
    const repeat = screen.getByRole('button', { name: /Repetir pedido/ })
    expect(repeat).toBeDisabled()
    expect(repeat).toHaveAccessibleDescription('Escanea el código QR de tu mesa para repetir este pedido.')
  })
})
