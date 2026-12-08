import { beforeEach, describe, expect, it, vi } from 'vitest'

// Each test loads the stores fresh, the way a page load or reload does.
async function loadStores() {
  vi.resetModules()
  const { useTableSessionStore } = await import('@shared/store/tableSessionStore')
  const { useCartStore, cartStorageKey } = await import('@shared/store/cartStore')
  return { useTableSessionStore, useCartStore, cartStorageKey }
}

const croquetas = { productId: 'p1', name: 'Croquetas', price: 8.5 }
const bravas    = { productId: 'p2', name: 'Bravas', price: 6 }

describe('cartStore', () => {
  beforeEach(() => {
    sessionStorage.clear()
  })

  it('saves the cart in sessionStorage under the table session key', async () => {
    const { useTableSessionStore, useCartStore, cartStorageKey } = await loadStores()
    useTableSessionStore.getState().start('qr-mesa-4', 'token-1', '2026-12-07T20:00:00Z')

    useCartStore.getState().addItem({ ...croquetas, quantity: 2 })

    const saved = JSON.parse(sessionStorage.getItem(cartStorageKey('qr-mesa-4')) ?? 'null')
    expect(saved.state.items).toHaveLength(1)
    expect(saved.state.items[0]).toMatchObject({ productId: 'p1', quantity: 2 })
  })

  it('brings the cart back after a reload', async () => {
    const first = await loadStores()
    first.useTableSessionStore.getState().start('qr-mesa-4', 'token-1', '2026-12-07T20:00:00Z')
    first.useCartStore.getState().addItem(croquetas)
    first.useCartStore.getState().addItem(bravas)

    const { useCartStore } = await loadStores()

    expect(useCartStore.getState().items.map((i) => i.productId)).toEqual(['p1', 'p2'])
    expect(useCartStore.getState().itemCount()).toBe(2)
  })

  it('keeps the cart when the session token is renewed', async () => {
    const { useTableSessionStore, useCartStore } = await loadStores()
    useTableSessionStore.getState().start('qr-mesa-4', 'token-1', '2026-12-07T20:00:00Z')
    useCartStore.getState().addItem(croquetas)

    useTableSessionStore.getState().renew('token-2', '2026-12-07T20:30:00Z')
    useTableSessionStore.getState().start('qr-mesa-4', 'token-3', '2026-12-07T21:00:00Z')

    expect(useCartStore.getState().items).toHaveLength(1)
  })

  it('gives another table its own cart and restores the first one on return', async () => {
    const { useTableSessionStore, useCartStore } = await loadStores()
    useTableSessionStore.getState().start('qr-mesa-4', 'token-1', '2026-12-07T20:00:00Z')
    useCartStore.getState().addItem(croquetas)

    useTableSessionStore.getState().start('qr-mesa-7', 'token-2', '2026-12-07T20:00:00Z')
    expect(useCartStore.getState().items).toEqual([])
    useCartStore.getState().addItem(bravas)

    useTableSessionStore.getState().start('qr-mesa-4', 'token-3', '2026-12-07T20:00:00Z')
    expect(useCartStore.getState().items.map((i) => i.productId)).toEqual(['p1'])
  })

  it('keeps the restaurant and table the new session already set', async () => {
    const { useTableSessionStore, useCartStore } = await loadStores()
    useCartStore.getState().setRestaurantId('r1')
    useCartStore.getState().setTableId('t4')

    useTableSessionStore.getState().start('qr-mesa-4', 'token-1', '2026-12-07T20:00:00Z')

    expect(useCartStore.getState()).toMatchObject({ restaurantId: 'r1', tableId: 't4', items: [] })
  })

  it('puts a removed line back in its place', async () => {
    const { useCartStore } = await loadStores()
    useCartStore.getState().addItem(croquetas)
    useCartStore.getState().addItem(bravas)
    const [first] = useCartStore.getState().items

    useCartStore.getState().removeItem(first!.key)
    useCartStore.getState().restoreItem(first!, 0)

    expect(useCartStore.getState().items.map((i) => i.productId)).toEqual(['p1', 'p2'])
  })

  it('starts the next round with no lines and no order note', async () => {
    const { useCartStore } = await loadStores()
    useCartStore.getState().addItem(croquetas)
    useCartStore.getState().setNotes('sin prisa')

    useCartStore.getState().nextRound({ id: 'o1', number: '1', round: 1, items: [], total: 8.5, createdAt: '' })

    expect(useCartStore.getState()).toMatchObject({ items: [], notes: '', round: 2 })
    expect(useCartStore.getState().completedOrders).toHaveLength(1)
  })
})
