import { beforeEach, describe, expect, it, vi } from 'vitest'
import { act, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { AxiosError, AxiosHeaders } from 'axios'
import { RouterProvider, createMemoryRouter } from 'react-router-dom'
import type { ReactNode } from 'react'
import TableLayout from '@features/menu/TableLayout'
import { ToastContainer } from '@shared/components/Toast'
import { useTableSessionStore } from '@shared/store/tableSessionStore'
import type { QRData } from '@features/menu/types'
import type { BillLine, BillPayment, TableBill } from './api'
import BillPage from './BillPage'

const { get, post, hub, stripe } = vi.hoisted(() => ({
  get:  vi.fn(),
  post: vi.fn(),
  hub:  { handlers: new Map<string, (...args: unknown[]) => void>() },
  stripe: {
    submit:         vi.fn(() => Promise.resolve({})),
    confirmPayment: vi.fn(() => Promise.resolve({})),
    // Real Stripe Elements cannot confirm once their <Elements> has gone from the page.
    mounted:        0,
  },
}))

vi.mock('@shared/api/axios', () => ({ apiClient: { get, post, put: vi.fn(), delete: vi.fn() } }))
vi.mock('@microsoft/signalr', () => {
  const connection = {
    state:          'Disconnected',
    on:             (name: string, handler: (...args: unknown[]) => void) => { hub.handlers.set(name, handler) },
    onreconnecting: () => undefined,
    onreconnected:  () => undefined,
    onclose:        () => undefined,
    start:          () => Promise.resolve(),
    stop:           () => Promise.resolve(),
    invoke:         () => Promise.resolve(),
  }
  class HubConnectionBuilder {
    withUrl()                { return this }
    withAutomaticReconnect() { return this }
    configureLogging()       { return this }
    build()                  { return connection }
  }
  return { HubConnectionBuilder, LogLevel: { Warning: 3 }, HubConnectionState: { Disconnected: 'Disconnected' } }
})
vi.mock('@stripe/stripe-js', () => ({ loadStripe: () => Promise.resolve({}) }))
// Stripe's elements live in iframes; stand-ins keep the page's own logic under test.
vi.mock('@stripe/react-stripe-js', async () => {
  const { useEffect } = await vi.importActual<typeof import('react')>('react')
  return {
  Elements: ({ children }: { children: ReactNode }) => {
    useEffect(() => {
      stripe.mounted += 1
      return () => { stripe.mounted -= 1 }
    }, [])
    return <>{children}</>
  },
  useStripe:              () => ({ confirmPayment: stripe.confirmPayment }),
  useElements:            () => ({ submit: stripe.submit }),
  ExpressCheckoutElement: () => null,
  PaymentElement:         ({ onChange }: { onChange: (e: { complete: boolean }) => void }) => (
    <button type="button" onClick={() => onChange({ complete: true })}>Tarjeta de prueba</button>
  ),
  }
})

// vaul drags with pointer capture and CSS transforms jsdom lacks; the sheet itself has its own tests.
vi.mock('@shared/components/Sheet', () => ({
  Sheet: ({ open, title, children, footer }: { open: boolean; title: string; children: ReactNode; footer?: ReactNode }) =>
    open ? <div role="dialog" aria-label={title}>{children}{footer}</div> : null,
}))

const QR: QRData = {
  restaurantId: 'r1', tableId: 't1', name: 'Mesa 4', restaurantName: 'El Rincón del Chef',
  description: null, timezone: 'Europe/Madrid', kitchenOpensAt: '00:00', kitchenClosesAt: '00:00',
  availableLocales: ['es'], vatRate: 0.1, onlinePaymentEnabled: true, upsellingEnabled: true,
  sessionToken: 'session', sessionExpiresAt: new Date(Date.now() + 60 * 60_000).toISOString(),
}

function line(id: string, name: string, lineTotal: number, state: BillLine['state'] = 'Unpaid', quantity = 1, orderId = 'o1'): BillLine {
  return { orderItemId: id, orderId, name, quantity, modifiers: [], lineTotal, state }
}

function bill(overrides: Partial<TableBill> = {}): TableBill {
  return {
    tableId: 't1', tableName: 'Mesa 4', rounds: 2, currency: 'EUR',
    total: 34.5, paid: 0, reserved: 0, remaining: 34.5, isSettled: false,
    splitMode: null, splitParts: null, equalSharesTaken: 0,
    lines: [
      line('i1', 'Croquetas de jamón ibérico', 8.5),
      line('i2', 'Gazpacho andaluz', 5.5),
      line('i3', 'Pan con tomate', 7, 'Unpaid', 2),
      line('i4', 'Patatas bravas', 5.5),
      line('i5', 'Caña', 5, 'Unpaid', 2),
      line('i6', 'Tarta de queso', 3),
    ],
    ...overrides,
  }
}

function payment(status: BillPayment['status']): BillPayment {
  return {
    id: 'p1', tableId: 't1', status, splitMode: 'Full', amount: 34.5, tipAmount: 0, chargedAmount: 34.5,
    currency: 'EUR', failureReason: null, receiptEmailed: false, orderIds: ['o0', 'o1'],
  }
}

let currentBill: TableBill
let currentPayment: BillPayment

function renderBill(initial: TableBill, entry = '/menu/QR1/bill') {
  currentBill = initial
  get.mockImplementation((url: string) => {
    if (url.startsWith('/v1/qr/')) return Promise.resolve({ data: QR })
    if (url === '/v1/tables/t1/bill') return Promise.resolve({ data: structuredClone(currentBill) })
    if (url === '/v1/payments/config') return Promise.resolve({ data: { publishableKey: 'pk_test_x' } })
    if (url === '/v1/payments/bill/p1') return Promise.resolve({ data: structuredClone(currentPayment) })
    return Promise.resolve({ data: [] })
  })
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  const router = createMemoryRouter(
    [{
      path: '/menu/:qrToken', element: <TableLayout />,
      children: [
        { path: 'order', element: <p>Carta</p> },
        { path: 'bill', element: <BillPage /> },
      ],
    }],
    { initialEntries: [entry] },
  )
  render(
    <QueryClientProvider client={client}>
      <RouterProvider router={router} />
      <ToastContainer />
    </QueryClientProvider>,
  )
  return router
}

const amountOf = (label: RegExp) => {
  const term = within(document.querySelector('dl')!).getByText(label)
  return term.nextElementSibling?.textContent?.replace(/\s/g, ' ')
}

beforeEach(() => {
  get.mockReset()
  post.mockReset()
  stripe.submit.mockClear()
  stripe.confirmPayment.mockReset().mockImplementation(() => Promise.resolve(
    stripe.mounted > 0 ? {} : { error: { type: 'invalid_request_error', message: 'Elements were removed' } }))
  hub.handlers.clear()
  sessionStorage.clear()
  useTableSessionStore.setState({ qrCode: null, token: null, expiresAt: null, endedBy: null })
})

describe('BillPage', () => {
  it('says it is loading while the bill is on its way', async () => {
    renderBill(bill())
    const answer = get.getMockImplementation()
    get.mockImplementation((url: string) =>
      url === '/v1/tables/t1/bill' ? new Promise(() => undefined) : answer?.(url))
    expect(await screen.findByRole('status', { name: 'Cargando…' })).toBeInTheDocument()
  })

  it('heads the bill with the table, its rounds and the total', async () => {
    renderBill(bill())

    expect(await screen.findByRole('heading', { level: 1, name: 'La cuenta' })).toBeInTheDocument()
    expect(screen.getByText(/Mesa 4 · 2 rondas · total 34,50/)).toBeInTheDocument()
    expect(amountOf(/Cuenta completa/)).toMatch(/34,50/)
    expect(amountOf(/Pagas tú/)).toMatch(/34,50/)
  })

  it('splits equally, rounds the share up and adds the tip on top', async () => {
    const user = userEvent.setup()
    renderBill(bill())

    await user.click(await screen.findByRole('radio', { name: 'A partes' }))
    await user.click(screen.getByRole('button', { name: 'Una persona más' }))
    await user.click(screen.getByRole('button', { name: 'Una persona más' }))
    await user.click(screen.getByRole('button', { name: /10\s%/ }))

    expect(screen.getByText('Tu parte (1 de 4)')).toBeInTheDocument()
    expect(amountOf(/Tu parte/)).toMatch(/8,63/)
    expect(amountOf(/^Propina$/)).toMatch(/0,86/)
    expect(amountOf(/Pagas tú/)).toMatch(/9,49/)
  })

  it('keeps the number of people another guest started the split with', async () => {
    renderBill(bill({ splitMode: 'Equal', splitParts: 3, equalSharesTaken: 1, paid: 11.5, remaining: 23 }))

    expect(await screen.findByText('Tu parte (2 de 3)')).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'A partes' })).toBeChecked()
    expect(screen.getByRole('button', { name: 'Una persona más' })).toBeDisabled()
    expect(amountOf(/Tu parte/)).toMatch(/11,50/)
  })

  it('pays by dish, and what others paid cannot be ticked', async () => {
    const user = userEvent.setup()
    renderBill(bill({ lines: [line('i1', 'Croquetas de jamón ibérico', 8.5, 'Paid'), line('i2', 'Gazpacho andaluz', 5.5), line('i6', 'Tarta de queso', 3)], paid: 8.5, remaining: 26 }))

    await user.click(await screen.findByRole('radio', { name: 'Por platos' }))
    const croquetas = screen.getByRole('checkbox', { name: /Croquetas/ })
    expect(croquetas).toHaveAttribute('aria-disabled', 'true')
    expect(within(croquetas).getByText('Pagado')).toBeInTheDocument()
    await user.click(croquetas)
    expect(croquetas).toHaveAttribute('aria-checked', 'false')

    await user.click(screen.getByRole('checkbox', { name: /Tarta de queso/ }))
    expect(amountOf(/Tus platos/)).toMatch(/3,00/)
  })

  it('drops a ticked dish as soon as another guest takes it', async () => {
    const user = userEvent.setup()
    renderBill(bill())

    await user.click(await screen.findByRole('radio', { name: 'Por platos' }))
    await user.click(screen.getByRole('checkbox', { name: /Tarta de queso/ }))
    expect(screen.getByRole('checkbox', { name: /Tarta de queso/ })).toHaveAttribute('aria-checked', 'true')

    currentBill = bill({ reserved: 3, lines: bill().lines.map((l) => (l.orderItemId === 'i6' ? { ...l, state: 'Reserved' } : l)) })
    act(() => { hub.handlers.get('BillUpdated')?.('t1') })

    const tarta = await screen.findByRole('checkbox', { name: /Tarta de queso.*Pagando otro comensal/ })
    expect(tarta).toHaveAttribute('aria-checked', 'false')
    expect(screen.getByText('Marca los platos que pagas tú.')).toBeInTheDocument()
  })

  it('reads a typed tip with a comma and refuses one that is not an amount', async () => {
    const user = userEvent.setup()
    renderBill(bill())

    await user.click(await screen.findByRole('button', { name: 'Otra' }))
    const input = screen.getByLabelText('Importe de la propina')
    expect(input).toHaveAttribute('inputmode', 'decimal')
    await user.type(input, '2,5')
    expect(amountOf(/^Propina$/)).toMatch(/2,50/)
    expect(amountOf(/Pagas tú/)).toMatch(/37,00/)

    await user.clear(input)
    await user.type(input, 'abc')
    expect(screen.getByRole('alert')).toHaveTextContent('Escribe un importe entre 0 y 500')
  })

  it('pays by card, sends the tip apart and waits for the API before saying it is paid', async () => {
    const user = userEvent.setup()
    currentPayment = payment('Pending')
    post.mockResolvedValue({ data: { paymentId: 'p1', clientSecret: 'pi_1_secret', amount: 34.5, tipAmount: 1.73, chargedAmount: 36.23, currency: 'EUR' } })
    const router = renderBill(bill())

    await user.click(await screen.findByRole('button', { name: /5\s%/ }))
    await user.click(await screen.findByRole('button', { name: 'Pagar con tarjeta' }))
    await user.click(await screen.findByRole('button', { name: 'Tarjeta de prueba' }))
    await user.click(screen.getByRole('button', { name: /Pagar 36,23/ }))

    await waitFor(() => expect(post).toHaveBeenCalledWith('/v1/tables/t1/bill/payments', {
      mode: 'Full', expectedAmount: 34.5, tipAmount: 1.73, method: 'Card',
    }))
    expect(stripe.confirmPayment).toHaveBeenCalledWith(expect.objectContaining({ clientSecret: 'pi_1_secret', redirect: 'if_required' }))
    expect(router.state.location.search).toBe('?payment=p1')
    expect(await screen.findByRole('heading', { name: 'Confirmando el pago…' })).toBeInTheDocument()

    currentPayment = { ...payment('Completed'), chargedAmount: 36.23 }
    currentBill = bill({ rounds: 0, total: 0, remaining: 0, lines: [] })
    act(() => { hub.handlers.get('BillUpdated')?.('t1') })

    expect(await screen.findByRole('heading', { name: 'Pago completado' })).toBeInTheDocument()
    expect(screen.getByText(/Has pagado 36,23/)).toBeInTheDocument()
    expect(screen.getByText('La cuenta de la mesa está pagada. ¡Gracias!')).toBeInTheDocument()
  })

  it('pays the last share even when its own reservation reaches the bill before Stripe confirms', async () => {
    const user = userEvent.setup()
    currentPayment = payment('Pending')
    const half = { splitMode: 'Equal' as const, splitParts: 2, total: 34.5 }
    post.mockImplementation(async () => {
      // The API tells the table at once; the phone reads its own reservation before Stripe answers.
      currentBill = bill({ ...half, equalSharesTaken: 2, paid: 17.25, reserved: 17.25, remaining: 0 })
      act(() => { hub.handlers.get('BillUpdated')?.('t1') })
      await waitFor(() => expect(screen.getByText('Todas las partes están pagadas o pagándose.')).toBeInTheDocument())
      return { data: { paymentId: 'p1', clientSecret: 'pi_1_secret', amount: 17.25, tipAmount: 0, chargedAmount: 17.25, currency: 'EUR' } }
    })
    const router = renderBill(bill({ ...half, equalSharesTaken: 1, paid: 17.25, remaining: 17.25 }))

    expect(await screen.findByText('Tu parte (2 de 2)')).toBeInTheDocument()
    await user.click(await screen.findByRole('button', { name: 'Pagar con tarjeta' }))
    await user.click(await screen.findByRole('button', { name: 'Tarjeta de prueba' }))
    await user.click(screen.getByRole('button', { name: /Pagar 17,25/ }))

    await waitFor(() => expect(stripe.confirmPayment).toHaveBeenCalled())
    await waitFor(() => expect(router.state.location.search).toBe('?payment=p1'))
    expect(post).not.toHaveBeenCalledWith('/v1/payments/bill/p1/cancel')
  })

  it('still says the table is paid when BillUpdated reads the payment again after the bill', async () => {
    currentPayment = payment('Completed')
    currentBill = bill({ rounds: 0, total: 0, remaining: 0, lines: [] })
    renderBill(currentBill, '/menu/QR1/bill?payment=p1')
    expect(await screen.findByText('La cuenta de la mesa está pagada. ¡Gracias!')).toBeInTheDocument()

    // Another phone's payment: both are read again, and the payment answers last.
    const answer = get.getMockImplementation()
    get.mockImplementation((url: string) => url === '/v1/payments/bill/p1'
      ? new Promise((resolve) => setTimeout(() => resolve(answer?.(url)), 50))
      : answer?.(url))
    act(() => { hub.handlers.get('BillUpdated')?.('t1') })
    await waitFor(() => expect(get.mock.calls.filter(([url]) => url === '/v1/payments/bill/p1').length).toBeGreaterThan(1))
    await new Promise((resolve) => setTimeout(resolve, 100))

    expect(screen.getByText('La cuenta de la mesa está pagada. ¡Gracias!')).toBeInTheDocument()
  })

  it('reads the bill again once the payment completes, even if BillUpdated never arrives', async () => {
    currentPayment = payment('Pending')
    renderBill(bill(), '/menu/QR1/bill?payment=p1')
    expect(await screen.findByRole('heading', { name: 'Confirmando el pago…' })).toBeInTheDocument()
    await waitFor(() => expect(get).toHaveBeenCalledWith('/v1/tables/t1/bill'))
    await waitFor(() => expect(get).toHaveBeenCalledWith('/v1/payments/bill/p1'))

    // The last share is paid: the API says so, but this phone's live connection stays silent.
    currentPayment = payment('Completed')
    currentBill = bill({ rounds: 0, total: 0, remaining: 0, lines: [] })

    expect(await screen.findByRole('heading', { name: 'Pago completado' }, { timeout: 5_000 })).toBeInTheDocument()
    expect(screen.queryByText(/^En la mesa quedan/)).not.toBeInTheDocument()
    expect(await screen.findByText('La cuenta de la mesa está pagada. ¡Gracias!')).toBeInTheDocument()
  })

  it('emails the receipt once the payment is complete', async () => {
    const user = userEvent.setup()
    currentPayment = payment('Completed')
    post.mockResolvedValue({ data: undefined })
    renderBill(bill(), '/menu/QR1/bill?payment=p1')

    await user.type(await screen.findByLabelText('Recibo por email'), 'ana@example.com')
    await user.click(screen.getByRole('button', { name: 'Enviar' }))

    expect(post).toHaveBeenCalledWith('/v1/payments/bill/p1/receipt', { email: 'ana@example.com' })
    expect(await screen.findByText('Te hemos enviado el recibo a ana@example.com.')).toBeInTheDocument()
  })

  it('shows a declined card as failed, with a retry that leads back to the bill', async () => {
    const user = userEvent.setup()
    currentPayment = payment('Failed')
    const router = renderBill(bill(), '/menu/QR1/bill?payment=p1')

    expect(await screen.findByRole('heading', { name: 'No se ha podido cobrar' })).toBeInTheDocument()
    expect(screen.getByText(/No se te ha cobrado nada/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Intentar de nuevo' }))

    expect(router.state.location.search).toBe('')
    expect(await screen.findByRole('heading', { level: 1, name: 'La cuenta' })).toBeInTheDocument()
  })

  it('says why when another guest took the part first', async () => {
    const user = userEvent.setup()
    const refused = new AxiosError('refused', undefined, undefined, undefined, {
      status: 422, statusText: '', headers: {}, config: { headers: new AxiosHeaders() },
      data: { status: 'error', message: 'taken', errors: ['bill.busy'] },
    })
    post.mockRejectedValue(refused)
    renderBill(bill())

    await user.click(await screen.findByRole('button', { name: 'Pagar con tarjeta' }))
    await user.click(await screen.findByRole('button', { name: 'Tarjeta de prueba' }))
    await user.click(screen.getByRole('button', { name: /Pagar 34,50/ }))

    expect(await screen.findByText('Otro comensal está pagando ahora mismo. Espera un momento.')).toBeInTheDocument()
    expect(stripe.confirmPayment).not.toHaveBeenCalled()
  })

  it('opened from the cart, picks that order\'s dishes and leaves the other rounds', async () => {
    renderBill(bill({ lines: [
      line('i1', 'Croquetas de jamón ibérico', 8.5, 'Unpaid', 1, 'o0'),
      line('i2', 'Gazpacho andaluz', 5.5, 'Unpaid', 1, 'o2'),
      line('i6', 'Tarta de queso', 3, 'Unpaid', 1, 'o2'),
    ], total: 17, remaining: 17 }), '/menu/QR1/bill?order=o2')

    expect(await screen.findByRole('radio', { name: 'Por platos' })).toBeChecked()
    expect(screen.getByRole('checkbox', { name: /Gazpacho/ })).toHaveAttribute('aria-checked', 'true')
    expect(screen.getByRole('checkbox', { name: /Tarta de queso/ })).toHaveAttribute('aria-checked', 'true')
    expect(screen.getByRole('checkbox', { name: /Croquetas/ })).toHaveAttribute('aria-checked', 'false')
    expect(amountOf(/Tus platos/)).toMatch(/8,50/)
  })

  it('asks how it went about the latest round once paid, and only once', async () => {
    currentPayment = payment('Completed')
    renderBill(bill(), '/menu/QR1/bill?payment=p1')

    expect(await screen.findByRole('dialog', { name: '¿Cómo fue tu experiencia?' })).toBeInTheDocument()
    expect(sessionStorage.getItem('rush-order-rating-asked:o1')).toBe('1')
  })

  it('does not ask again for a round tracking already asked about', async () => {
    sessionStorage.setItem('rush-order-rating-asked:o1', '1')
    currentPayment = payment('Completed')
    renderBill(bill(), '/menu/QR1/bill?payment=p1')

    expect(await screen.findByRole('heading', { name: 'Pago completado' })).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('tells the guest there is nothing to pay once the bill is settled', async () => {
    renderBill(bill({ rounds: 0, total: 0, remaining: 0, lines: [] }))

    expect(await screen.findByRole('heading', { name: 'No hay nada por pagar' })).toBeInTheDocument()
  })

  // Stripe cannot charge 0, so the guest closes it instead, as staff would at the till.
  it('closes a bill of nothing without going through Stripe', async () => {
    const user = userEvent.setup()
    const free = bill({ rounds: 1, total: 0, remaining: 0, lines: [line('i1', 'Café de la casa', 0)] })
    post.mockImplementation(() => {
      currentBill = bill({ rounds: 0, total: 0, remaining: 0, lines: [] })
      return Promise.resolve({ data: undefined })
    })
    renderBill(free)

    expect(await screen.findByRole('heading', { name: /Esta cuenta suma 0,00/ })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Pagar con tarjeta' })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Cerrar la cuenta' }))

    expect(await screen.findByRole('heading', { name: 'Cuenta cerrada' })).toBeInTheDocument()
    expect(post).toHaveBeenCalledWith('/v1/tables/t1/bill/close')
    expect(stripe.confirmPayment).not.toHaveBeenCalled()
    await user.click(screen.getByRole('button', { name: 'Volver a la carta' }))
    expect(await screen.findByText('Carta')).toBeInTheDocument()
  })

  it('says so when a bill of nothing gained a dish before it was closed', async () => {
    const user = userEvent.setup()
    post.mockRejectedValue(new AxiosError('refused', undefined, undefined, undefined, {
      status: 422, statusText: '', headers: {}, config: { headers: new AxiosHeaders() },
      data: { status: 'error', message: 'changed', errors: ['bill.amount_changed'] },
    }))
    renderBill(bill({ rounds: 1, total: 0, remaining: 0, lines: [line('i1', 'Café de la casa', 0)] }))

    await user.click(await screen.findByRole('button', { name: 'Cerrar la cuenta' }))

    expect(await screen.findByText('La cuenta ha cambiado. Revisa el importe y vuelve a pagar.')).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Cuenta cerrada' })).not.toBeInTheDocument()
  })

  it('offers a retry when the bill cannot load', async () => {
    renderBill(bill())
    get.mockImplementation((url: string) => {
      if (url.startsWith('/v1/qr/')) return Promise.resolve({ data: QR })
      return Promise.reject(new Error('offline'))
    })

    expect(await screen.findByRole('heading', { name: 'No se ha podido cargar la cuenta' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Intentar de nuevo' })).toBeInTheDocument()
  })
})
