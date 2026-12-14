import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { render, screen, within, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { RouterProvider, createMemoryRouter } from 'react-router-dom'
import { AxiosError, AxiosHeaders } from 'axios'
import i18n from '@app/i18n'
import TableLayout from './TableLayout'
import LandingPage from './LandingPage'
import type { QRData } from './types'

const { get, post } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn() }))
vi.mock('@shared/api/axios', () => ({ apiClient: { get, post } }))

const QR: QRData = {
  restaurantId:     'r1',
  tableId:          't1',
  name:             'Mesa 4',
  restaurantName:   'El Rincón del Chef',
  description:      'Cocina de mercado y tapas',
  timezone:         'Europe/Madrid',
  kitchenOpensAt:   '13:00',
  kitchenClosesAt:  '23:30',
  availableLocales: ['es'],
  sessionToken:     'session',
  sessionExpiresAt: '2026-07-15T23:59:00+02:00',
}

function httpError(status?: number) {
  const response = status === undefined
    ? undefined
    : { status, statusText: '', headers: {}, config: { headers: new AxiosHeaders() }, data: {} }
  return new AxiosError('failed', undefined, undefined, undefined, response)
}

function renderLanding() {
  const client = new QueryClient({ defaultOptions: { queries: { retryDelay: 0 } } })
  const router = createMemoryRouter(
    [{
      path:     '/menu/:qrToken',
      element:  <TableLayout />,
      children: [
        { index: true, element: <LandingPage /> },
        { path: 'order', element: <p>carta</p> },
        { path: 'bill', element: <p>cuenta</p> },
      ],
    }],
    { initialEntries: ['/menu/QR1'] },
  )
  render(<QueryClientProvider client={client}><RouterProvider router={router} /></QueryClientProvider>)
  return router
}

// 2026-07-15 is summer time in Madrid (UTC+2).
const madrid = (hhmm: string) => new Date(`2026-07-15T${hhmm}:00+02:00`)

describe('LandingPage', () => {
  beforeEach(async () => {
    get.mockReset()
    post.mockReset()
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(madrid('20:00'))
    await i18n.changeLanguage('es')
  })

  afterEach(() => { vi.useRealTimers() })

  it('welcomes the guest to the restaurant while the kitchen is open', async () => {
    get.mockResolvedValue({ data: QR })
    const router = renderLanding()

    expect(await screen.findByRole('heading', { name: 'El Rincón del Chef' })).toBeInTheDocument()
    expect(screen.getByText('Mesa 4')).toBeInTheDocument()
    expect(screen.getByText('Cocina de mercado y tapas')).toBeInTheDocument()
    expect(screen.getByText('Cocina abierta hasta las 23:30')).toBeInTheDocument()
    expect(screen.getAllByRole('listitem')).toHaveLength(3)

    await userEvent.click(screen.getByRole('button', { name: 'Ver la carta y pedir' }))
    expect(router.state.location.pathname).toBe('/menu/QR1/order')
  })

  it('leaves the description out when the restaurant has none', async () => {
    get.mockResolvedValue({ data: { ...QR, description: null } })
    renderLanding()

    await screen.findByRole('heading', { name: 'El Rincón del Chef' })
    expect(screen.queryByText('Cocina de mercado y tapas')).not.toBeInTheDocument()
  })

  it('disables ordering and says when the kitchen opens while it is closed', async () => {
    vi.setSystemTime(madrid('11:00'))
    get.mockResolvedValue({ data: QR })
    renderLanding()

    expect(await screen.findByText('Cocina cerrada · abre a las 13:00')).toBeInTheDocument()
    const order = screen.getByRole('button', { name: 'Ver la carta y pedir' })
    expect(order).toBeDisabled()
    expect(order).toHaveAccessibleDescription(/Podrás pedir desde las 13:00/)
    expect(screen.getByRole('button', { name: 'Llamar al camarero' })).toBeEnabled()
  })

  it('calls the waiter for this table once', async () => {
    get.mockResolvedValue({ data: QR })
    post.mockResolvedValue({ data: {} })
    renderLanding()

    await userEvent.click(await screen.findByRole('button', { name: 'Llamar al camarero' }))

    const called = await screen.findByRole('button', { name: 'Camarero avisado' })
    expect(called).toBeDisabled()
    expect(post).toHaveBeenCalledWith('/v1/service-requests', { tableId: 't1', type: 'CallWaiter' })
  })

  // Whoever pays a share may not have ordered from their own phone.
  it('leads a guest who has not ordered to the open bill of the table', async () => {
    get.mockImplementation((url: string) => Promise.resolve({
      data: url === '/v1/tables/t1/bill' ? { rounds: 2, isSettled: false } : QR,
    }))
    const router = renderLanding()

    await userEvent.click(await screen.findByRole('button', { name: 'Ver la cuenta de la mesa' }))
    expect(router.state.location.pathname).toBe('/menu/QR1/bill')
  })

  it('offers no bill while the table has not ordered anything', async () => {
    get.mockImplementation((url: string) => Promise.resolve({
      data: url === '/v1/tables/t1/bill' ? { rounds: 0, isSettled: false } : QR,
    }))
    renderLanding()

    expect(await screen.findByRole('heading', { name: 'El Rincón del Chef' })).toBeInTheDocument()
    await waitFor(() => { expect(get).toHaveBeenCalledWith('/v1/tables/t1/bill') })
    expect(screen.queryByRole('button', { name: 'Ver la cuenta de la mesa' })).not.toBeInTheDocument()
  })

  it('names each language button starting with the code it shows', async () => {
    get.mockResolvedValue({ data: QR })
    renderLanding()

    const group = await screen.findByRole('group', { name: 'Idioma' })
    expect(within(group).getAllByRole('button').map((b) => [b.textContent, b.getAttribute('aria-label')]))
      .toEqual([['es', 'ES, Español'], ['ca', 'CA, Català'], ['en', 'EN, English'], ['fr', 'FR, Français']])
  })

  it('switches the language and keeps the choice', async () => {
    get.mockResolvedValue({ data: QR })
    renderLanding()

    await userEvent.click(await screen.findByRole('button', { name: 'EN, English' }))

    expect(await screen.findByText('Kitchen open until 23:30')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'EN, English' })).toHaveAttribute('aria-pressed', 'true')
    expect(localStorage.getItem('i18nextLng')).toBe('en')
    expect(document.documentElement.lang).toBe('en')
  })

  it.each(['ca', 'en', 'fr'])('has every welcome string in %s', (lng) => {
    const flatten = (o: object, prefix = ''): string[] =>
      Object.entries(o).flatMap(([k, v]) =>
        typeof v === 'object' && v !== null ? flatten(v as object, `${prefix}${k}.`) : [`${prefix}${k}`])
    const keys = flatten(i18n.getResourceBundle('es', 'translation').landing as object)
    const other = flatten(i18n.getResourceBundle(lng, 'translation').landing as object)
    expect(other).toEqual(keys)
  })

  it('shows its own screen when the code is no longer valid', async () => {
    get.mockRejectedValue(httpError(404))
    renderLanding()

    expect(await screen.findByRole('heading', { name: 'Este código ya no es válido' })).toBeInTheDocument()
    expect(screen.getByText(/Vuelve a escanear el código QR/)).toBeInTheDocument()
    expect(get).toHaveBeenCalledTimes(1)
  })

  it('offers a retry when the network fails', async () => {
    get.mockRejectedValue(httpError())
    renderLanding()

    expect(await screen.findByRole('heading', { name: 'No hemos podido conectar' })).toBeInTheDocument()

    get.mockResolvedValue({ data: QR })
    await userEvent.click(screen.getByRole('button', { name: 'Intentar de nuevo' }))
    expect(await screen.findByRole('heading', { name: 'El Rincón del Chef' })).toBeInTheDocument()
  })
})
