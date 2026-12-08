import { create } from 'zustand'
import { persist, createJSONStorage } from 'zustand/middleware'
import { useTableSessionStore } from '@shared/store/tableSessionStore'
import type { CartItem, CartModifier, CompletedOrder } from '@shared/types'

const CART_KEY = 'rush-order-cart'

// One cart per table session, so a guest who scans another table in the same tab does not
// carry the first table's order over. The QR code names the session: the token behind it is
// renewed every half hour and on every reload, the code stays the same.
export function cartStorageKey(qrCode: string | null): string {
  return qrCode === null ? CART_KEY : `${CART_KEY}:${qrCode}`
}

const emptyCart = { items: [], notes: '', round: 1, completedOrders: [] }

// The same dish with the same options and note is one line; any difference is another.
function makeKey(productId: string, notes: string | undefined, modifiers: CartModifier[]): string {
  const options = modifiers.map((m) => m.optionId).sort().join('|')
  return `${productId}::${notes ?? ''}::${options}`
}

interface AddItemInput {
  productId:  string
  name:       string
  price:      number
  quantity?:  number
  notes?:     string
  modifiers?: CartModifier[]
}

interface CartStore {
  items:           CartItem[]
  // The note for the whole order ("allergies, bring the gazpacho first"); it goes with the round.
  notes:           string
  restaurantId:    string | null
  tableId:         string | null
  round:           number
  completedOrders: CompletedOrder[]

  addItem:         (input: AddItemInput) => void
  removeItem:      (key: string) => void
  // Puts a removed line back where it was, for "undo".
  restoreItem:     (item: CartItem, index: number) => void
  setNotes:        (notes: string) => void
  updateQuantity:  (key: string, quantity: number) => void
  clear:           () => void
  setRestaurantId: (id: string) => void
  setTableId:      (id: string) => void
  nextRound:       (order: CompletedOrder) => void

  total:     () => number
  itemCount: () => number
}

export const useCartStore = create<CartStore>()(
  persist(
    (set, get) => ({
      ...emptyCart,
      restaurantId:    null,
      tableId:         null,

      addItem: (input) =>
        set((s) => {
          const qty       = input.quantity ?? 1
          const notes     = input.notes
          const modifiers = input.modifiers ?? []
          const key       = makeKey(input.productId, notes, modifiers)
          const existing  = s.items.find((i) => i.key === key)

          if (existing !== undefined) {
            return {
              items: s.items.map((i) =>
                i.key === key ? { ...i, quantity: i.quantity + qty } : i,
              ),
            }
          }

          const base = { key, productId: input.productId, name: input.name, price: input.price, quantity: qty, modifiers }
          const newItem: CartItem = notes !== undefined ? { ...base, notes } : base
          return { items: [...s.items, newItem] }
        }),

      removeItem: (key) =>
        set((s) => ({ items: s.items.filter((i) => i.key !== key) })),

      restoreItem: (item, index) =>
        set((s) => {
          if (s.items.some((i) => i.key === item.key)) return s
          const items = [...s.items]
          items.splice(Math.min(index, items.length), 0, item)
          return { items }
        }),

      setNotes: (notes) => set({ notes }),

      updateQuantity: (key, quantity) =>
        set((s) => ({
          items: quantity <= 0
            ? s.items.filter((i) => i.key !== key)
            : s.items.map((i) => i.key === key ? { ...i, quantity } : i),
        })),

      clear:           () => set({ items: [] }),
      setRestaurantId: (id) => set({ restaurantId: id }),
      setTableId:      (id) => set({ tableId: id }),

      nextRound: (order) =>
        set((s) => ({
          items:           [],
          notes:           '',
          round:           s.round + 1,
          completedOrders: [...s.completedOrders, order],
        })),

      total:     () => get().items.reduce((sum, i) => sum + i.price * i.quantity, 0),
      itemCount: () => get().items.reduce((n, i) => n + i.quantity, 0),
    }),
    {
      name:    cartStorageKey(useTableSessionStore.getState().qrCode),
      storage: createJSONStorage(() => sessionStorage),
      partialize: (s) => ({
        items:           s.items,
        notes:           s.notes,
        restaurantId:    s.restaurantId,
        tableId:         s.tableId,
        round:           s.round,
        completedOrders: s.completedOrders,
      }),
    },
  ),
)

// Moving to another table session swaps the cart: the one in memory is already saved under its
// own key, so load the new session's cart, or start an empty one. Restaurant and table stay,
// because the QR response that opened the new session may already have set them.
useTableSessionStore.subscribe((state, previous) => {
  if (state.qrCode === previous.qrCode) return

  const name = cartStorageKey(state.qrCode)
  useCartStore.persist.setOptions({ name })
  if (sessionStorage.getItem(name) === null) useCartStore.setState(emptyCart)
  else void useCartStore.persist.rehydrate()
})
