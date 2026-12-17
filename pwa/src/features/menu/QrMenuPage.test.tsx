import { describe, it, expect, vi, beforeEach } from 'vitest'
import { act, fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { RouterProvider, createMemoryRouter } from 'react-router-dom'
import TableLayout from './TableLayout'
import QrMenuPage from './QrMenuPage'
import { ToastContainer } from '@shared/components/Toast'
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
        {
          id: 'croq', name: 'Croquetas de jamón ibérico', price: 8.5, isAvailable: true, tags: ['popular'],
          description: 'Caseras, con jamón ibérico de bellota y bechamel cremosa. Fritas al momento.',
          allergens: ['gluten', 'leche'],
          optionGroups: [
            {
              id: 'size', name: 'Ración', selection: 'single', required: true, maxSelections: null,
              options: [
                { id: 'half', name: 'Media ración · 6 uds', supplement: 0, isAvailable: true },
                { id: 'full', name: 'Ración · 12 uds', supplement: 7, isAvailable: true },
              ],
            },
            {
              id: 'extras', name: 'Extras', selection: 'multiple', required: false, maxSelections: 1,
              options: [
                { id: 'alioli', name: 'Alioli', supplement: 0.8, isAvailable: true },
                { id: 'brava', name: 'Salsa brava', supplement: 0.6, isAvailable: true },
              ],
            },
          ],
        },
        { id: 'gaz',  name: 'Gazpacho andaluz', price: 5.5, isAvailable: true, tags: ['vegan', 'glutenFree'], allergens: [], optionGroups: [] },
        { id: 'brav', name: 'Patatas bravas', price: 5.5, isAvailable: false, tags: [], allergens: ['huevo'], optionGroups: [] },
      ],
    },
    {
      id: 'desserts', name: 'Postres', displayOrder: 1,
      products: [{ id: 'flan', name: 'Flan', price: 4, isAvailable: true, tags: [], allergens: ['huevo', 'leche'], optionGroups: [] }],
    },
  ],
}

interface Answers {
  qr?:   () => Promise<unknown>
  menu?: () => Promise<unknown>
}

function renderMenu(entry = '/menu/QR1/order', answers: Answers = {}) {
  get.mockImplementation((url: string) => {
    if (url.startsWith('/v1/qr/')) return answers.qr?.() ?? Promise.resolve({ data: QR })
    if (url.startsWith('/v1/menu/public/')) return answers.menu?.() ?? Promise.resolve({ data: structuredClone(MENU) })
    return Promise.resolve({ data: [] })
  })
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  const router = createMemoryRouter(
    [{ path: '/menu/:qrToken', element: <TableLayout />, children: [{ path: 'order', element: <QrMenuPage /> }] }],
    { initialEntries: ['/menu/QR1/order', entry].filter((e, i, all) => all.indexOf(e) === i).slice(-1) },
  )
  render(
    <QueryClientProvider client={client}>
      <RouterProvider router={router} />
      <ToastContainer />
    </QueryClientProvider>,
  )
  return router
}

// The sheet's drag handling needs pointer capture, which jsdom lacks: click without pointer events.
const press = (element: HTMLElement) => fireEvent.click(element)
// Prices carry a no-break space before the euro sign; a leading ^ anchors the match.
const euros = (text: string) =>
  new RegExp(text.replace(/[+.()]/g, '\\$&').replace(' €', '\\s€'))

async function openCroquetas() {
  await userEvent.click(await screen.findByRole('button', { name: 'Croquetas de jamón ibérico, ver detalle' }))
  return screen.findByRole('dialog', { name: 'Croquetas de jamón ibérico' })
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

  describe('loading, empty, error and offline', () => {
    const offlineError = () => Promise.reject(Object.assign(new Error('Network Error'), { isAxiosError: true }))

    it('shows the skeleton while the menu loads', async () => {
      renderMenu(undefined, { menu: () => new Promise(() => undefined) })
      expect(await screen.findByRole('status', { name: 'Cargando…' })).toBeInTheDocument()
      expect(screen.queryByRole('heading', { name: 'El Rincón del Chef' })).not.toBeInTheDocument()
    })

    it('says the menu is empty instead of showing a blank page', async () => {
      renderMenu(undefined, { menu: () => Promise.resolve({ data: { categories: [] } }) })
      expect(await screen.findByText('La carta está vacía ahora mismo')).toBeInTheDocument()
      expect(screen.getByText('La carta está vacía ahora mismo').closest('[role="status"]')).not.toBeNull()
    })

    it('says the menu could not load and retries it', async () => {
      let menu: () => Promise<unknown> = offlineError
      renderMenu(undefined, { menu: () => menu() })
      expect(await screen.findByRole('heading', { name: 'No se ha podido cargar la carta' })).toBeInTheDocument()

      menu = () => Promise.resolve({ data: structuredClone(MENU) })
      await userEvent.click(screen.getByRole('button', { name: 'Intentar de nuevo' }))
      expect(await screen.findByText('Gazpacho andaluz')).toBeInTheDocument()
    })

    it('shows a connection error with a retry when the table cannot be reached', async () => {
      renderMenu(undefined, { qr: offlineError, menu: offlineError })
      // A dropped connection is worth one more try before the screen gives up, a second later.
      expect(await screen.findByRole('button', { name: 'Intentar de nuevo' }, { timeout: 3000 })).toBeInTheDocument()
      expect(screen.queryByText('Gazpacho andaluz')).not.toBeInTheDocument()
    })

    it('keeps the menu on screen and says so when the phone goes offline', async () => {
      renderMenu()
      expect(await screen.findByText('Gazpacho andaluz')).toBeInTheDocument()

      vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)
      act(() => { window.dispatchEvent(new Event('offline')) })
      expect(screen.getByText(/^Sin conexión\./)).toBeInTheDocument()
      expect(screen.getByText('Gazpacho andaluz')).toBeInTheDocument()

      vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true)
      act(() => { window.dispatchEvent(new Event('online')) })
      expect(screen.queryByText(/^Sin conexión\./)).not.toBeInTheDocument()
    })
  })

  it('shows the header, the category chips and every dish', async () => {
    renderMenu()

    expect(await screen.findByRole('heading', { name: 'El Rincón del Chef' })).toBeInTheDocument()
    expect(await screen.findByText('Croquetas de jamón ibérico')).toBeInTheDocument()
    expect(screen.getByText('Mesa 4')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Iniciar sesión' })).toBeInTheDocument()
    const chips = within(screen.getByRole('navigation', { name: 'Categorías' })).getAllByRole('button')
    expect(chips.map((c) => c.textContent)).toEqual(['Entrantes', 'Postres'])
    // jsdom lays nothing out, so which section is under the header is left to the browser tests.
    // The active chip is measured on the next animation frame, after the dishes are on screen.
    await vi.waitFor(() =>
      expect(chips.filter((c) => c.getAttribute('aria-pressed') === 'true')).toHaveLength(1))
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

  it('reads the menu again when the restaurant edits it', async () => {
    let menu = structuredClone(MENU)
    renderMenu(undefined, { menu: () => Promise.resolve({ data: menu }) })
    await screen.findByText('Gazpacho andaluz')
    await vi.waitFor(() => expect(hub.handlers.has('MenuChanged')).toBe(true))
    const reads = () => get.mock.calls.filter(([url]) => String(url).startsWith('/v1/menu/public/')).length
    const before = reads()

    menu = structuredClone(MENU)
    menu.categories[0]!.products[1]!.name = 'Gazpacho de la casa'
    act(() => {
      hub.handlers.get('MenuChanged')?.('r1')
      hub.handlers.get('MenuChanged')?.('r1')
    })

    expect(await screen.findByText('Gazpacho de la casa', {}, { timeout: 4_000 })).toBeInTheDocument()
    expect(reads()).toBe(before + 1)
  })

  describe('dish sheet', () => {
    it('shows the dish in full with its allergens by name and its portions with full prices', async () => {
      renderMenu()
      const sheet = await openCroquetas()

      expect(within(sheet).getByRole('heading', { name: 'Croquetas de jamón ibérico' })).toBeInTheDocument()
      expect(within(sheet).getByText(/Fritas al momento/)).toBeInTheDocument()
      expect(within(sheet).getByText('Lo más pedido')).toBeInTheDocument()
      const allergens = within(sheet).getByRole('region', { name: 'Alérgenos' })
      expect(within(allergens).getAllByRole('listitem').map((li) => li.textContent)).toEqual(['Gluten', 'Leche'])
      const portions = within(sheet).getByRole('radiogroup', { name: 'Ración' })
      expect(within(portions).getByRole('radio', { name: /Media ración/ })).toHaveAttribute('aria-checked', 'true')
      expect(within(portions).getByRole('radio', { name: /Ración · 12 uds/ })).toHaveTextContent(euros('15,50 €'))
      // An extra reads as its name and what it adds.
      expect(within(sheet).getByRole('checkbox', { name: /^Alioli\s*\+0,80\s€$/ })).not.toBeChecked()
      expect(within(sheet).getByRole('button', { name: euros('Añadir · 8,50 €') })).toBeInTheDocument()
    })

    it('recalculates the total with every option and the quantity', async () => {
      renderMenu()
      const sheet = await openCroquetas()

      press(within(sheet).getByRole('radio', { name: /Ración · 12 uds/ }))
      expect(within(sheet).getByRole('button', { name: euros('Añadir · 15,50 €') })).toBeInTheDocument()
      press(within(sheet).getByRole('checkbox', { name: /Alioli/ }))
      expect(within(sheet).getByRole('button', { name: euros('Añadir · 16,30 €') })).toBeInTheDocument()
      // One extra at most: the other one cannot be picked until the first is dropped.
      expect(within(sheet).getByRole('checkbox', { name: /Salsa brava/ })).toBeDisabled()
      press(within(sheet).getByRole('button', { name: 'Añadir una' }))
      press(within(sheet).getByRole('button', { name: 'Añadir una' }))
      expect(within(sheet).getByRole('button', { name: euros('Añadir · 48,90 €') })).toBeInTheDocument()
      press(within(sheet).getByRole('checkbox', { name: /Alioli/ }))
      press(within(sheet).getByRole('checkbox', { name: /Salsa brava/ }))
      press(within(sheet).getByRole('radio', { name: /Media ración/ }))
      press(within(sheet).getByRole('button', { name: 'Quitar una' }))
      expect(within(sheet).getByRole('button', { name: euros('Añadir · 18,20 €') })).toBeInTheDocument()
    })

    it('adds the dish with its options and note, closes, says so and updates the order bar', async () => {
      const router = renderMenu()
      const sheet = await openCroquetas()

      press(within(sheet).getByRole('radio', { name: /Ración · 12 uds/ }))
      press(within(sheet).getByRole('button', { name: 'Añadir una' }))
      const note = within(sheet).getByRole('textbox', { name: 'Nota para cocina' })
      expect(note).toHaveAttribute('maxLength', '140')
      fireEvent.change(note, { target: { value: '  bien doradas ' } })
      expect(note).toHaveAccessibleDescription('15 de 140 caracteres')
      press(within(sheet).getByRole('button', { name: euros('Añadir · 31,00 €') }))

      await vi.waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
      expect(router.state.location.search).toBe('')
      expect(screen.getByText('Añadidos al pedido: 2 × Croquetas de jamón ibérico')).toBeInTheDocument()
      expect(screen.getByRole('button', { name: euros('^Ver pedido: 2 platos, 31,00 €') })).toBeInTheDocument()
      expect(useCartStore.getState().items).toEqual([
        expect.objectContaining({
          productId: 'croq', price: 15.5, quantity: 2, notes: 'bien doradas',
          modifiers: [{ optionId: 'full', name: 'Ración', value: 'Ración · 12 uds', price: 7 }],
        }),
      ])
    })

    it('starts afresh every time the sheet opens', async () => {
      renderMenu()
      let sheet = await openCroquetas()
      press(within(sheet).getByRole('radio', { name: /Ración · 12 uds/ }))
      press(within(sheet).getByRole('button', { name: 'Añadir una' }))
      fireEvent.change(within(sheet).getByRole('textbox', { name: 'Nota para cocina' }), { target: { value: 'x' } })
      press(within(sheet).getByRole('button', { name: 'Cerrar' }))
      await vi.waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())

      sheet = await openCroquetas()

      expect(within(sheet).getByRole('radio', { name: /Media ración/ })).toHaveAttribute('aria-checked', 'true')
      expect(within(sheet).getByRole('textbox', { name: 'Nota para cocina' })).toHaveValue('')
      expect(within(sheet).getByRole('button', { name: euros('Añadir · 8,50 €') })).toBeInTheDocument()
    })

    it('opens the sheet from the quick add of a dish that needs a choice', async () => {
      renderMenu()
      await userEvent.click(await screen.findByRole('button', { name: 'Añadir Croquetas de jamón ibérico: elige las opciones' }))

      expect(await screen.findByRole('dialog', { name: 'Croquetas de jamón ibérico' })).toBeInTheDocument()
      expect(useCartStore.getState().items).toEqual([])
    })

    it('puts the dish in the address so going back closes the sheet', async () => {
      const router = renderMenu()
      await openCroquetas()
      expect(router.state.location.search).toBe('?dish=croq')

      await act(() => router.navigate(-1))

      await vi.waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
      expect(router.state.location.pathname).toBe('/menu/QR1/order')
    })

    it('opens a dish from a link and closes it without leaving the menu', async () => {
      const router = renderMenu('/menu/QR1/order?dish=croq')
      const sheet = await screen.findByRole('dialog', { name: 'Croquetas de jamón ibérico' })

      press(within(sheet).getByRole('button', { name: 'Cerrar' }))

      await vi.waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
      expect(router.state.location.pathname).toBe('/menu/QR1/order')
      expect(router.state.location.search).toBe('')
    })

    it('drops a link to a dish that is not on the menu', async () => {
      const router = renderMenu('/menu/QR1/order?dish=gone')
      await screen.findByText('Gazpacho andaluz')

      await vi.waitFor(() => expect(router.state.location.search).toBe(''))
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    })

    it('keeps keyboard focus inside the sheet', async () => {
      renderMenu()
      const sheet = await openCroquetas()

      await vi.waitFor(() => expect(sheet).toContainElement(document.activeElement as HTMLElement))
      expect(sheet).toHaveAttribute('role', 'dialog')
      expect(screen.getByRole('button', { name: 'Iniciar sesión', hidden: true }).closest('[aria-hidden="true"]'))
        .not.toBeNull()
    })
  })
})
