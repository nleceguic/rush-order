import { mediaUrl } from '@shared/api/baseUrl'
import { computeVatBreakdown } from '@shared/utils/vat'
import type { CartItem } from '@shared/types'
import type { MenuProduct } from '@features/menu/types'
import type { Recommendation } from '@features/recommendations/hooks/useRecommendations'
import { needsChoice } from '@features/menu/utils/options'

export type PayTiming = 'later' | 'now'

// Money is summed in cents so 3 × 8,50 + 5,50 is 31,00 €, never 30,999999 €.
const toCents = (euros: number) => Math.round(euros * 100)

export function lineTotal(item: Pick<CartItem, 'price' | 'quantity'>): number {
  return (toCents(item.price) * item.quantity) / 100
}

export interface CartTotals {
  subtotal: number
  discount: number
  base:     number
  vat:      number
  total:    number
}

/**
 * The breakdown the guest sees, worked out the way the server prices the order: prices include
 * VAT, the points discount comes off before VAT is split out, and VAT is rounded to the cent.
 */
export function cartTotals(items: CartItem[], vatRate: number, discount = 0): CartTotals {
  const subtotal = items.reduce((cents, i) => cents + toCents(lineTotal(i)), 0) / 100
  const applied  = Math.min(discount, subtotal)
  const { base, vat, total } = computeVatBreakdown(subtotal, vatRate, applied)
  return { subtotal, discount: applied, base, vat, total }
}

const POINTS_PER_EURO   = 100
const MAX_DISCOUNT_SHARE = 20 // per cent of the order, the server's loyalty policy

/** At most a fifth of the order can be paid with points, and never more than the balance. */
export function maxRedeemablePoints(balance: number, subtotal: number): number {
  // A point is worth a cent, so the cap in points is that share of the order in cents.
  const byPolicy = Math.floor((toCents(subtotal) * MAX_DISCOUNT_SHARE) / 100) * (POINTS_PER_EURO / 100)
  return Math.max(0, Math.min(balance, byPolicy))
}

export const pointsToEuros = (points: number) => points / POINTS_PER_EURO

export interface OrderRequest {
  tableId:         string
  customerId:      null
  source:          'QR'
  notes:           string | null
  items:           { productId: string; quantity: number; notes: string | null; optionIds: string[] }[]
  redeemedPoints?: number
}

/**
 * The body of POST /v1/orders. Every round, the first or a later one, is a new order on the same
 * table: the table's bill is all its unpaid orders. Only ids and quantities travel; the server
 * prices dishes and options itself.
 */
export function buildOrderRequest(
  tableId: string,
  items: CartItem[],
  notes: string,
  redeemedPoints = 0,
): OrderRequest {
  const trimmed = notes.trim()
  return {
    tableId,
    customerId: null,
    source:     'QR',
    notes:      trimmed.length > 0 ? trimmed : null,
    items:      items.map((i) => ({
      productId: i.productId,
      quantity:  i.quantity,
      notes:     i.notes ?? null,
      optionIds: i.modifiers.map((m) => m.optionId),
    })),
    ...(redeemedPoints > 0 ? { redeemedPoints } : {}),
  }
}

/** Another round when the table already has an open order, whoever at the table placed it. */
export function isAnotherRound(openOrders: readonly unknown[] | undefined, roundsSentFromHere: number): boolean {
  return (openOrders?.length ?? 0) > 0 || (openOrders === undefined && roundsSentFromHere > 0)
}

export interface Suggestion {
  productId: string
  name:      string
  price:     number
  imageUrl?: string
}

/**
 * What the pairing rules suggest, minus what is already in the order. The quick add puts in a
 * plain unit, so a dish that is sold out or needs a choice first (its portion, say) is left out;
 * names and prices come from the menu, which is in the guest's language and live.
 */
export function pickSuggestions(
  recommendations: Recommendation[],
  items: CartItem[],
  products: Map<string, MenuProduct>,
  limit = 3,
): Suggestion[] {
  const inCart = new Set(items.map((i) => i.productId))
  const picked: Suggestion[] = []
  for (const r of recommendations) {
    if (picked.length === limit) break
    const product = products.get(r.productId)
    if (inCart.has(r.productId) || product === undefined || !product.isAvailable || needsChoice(product)) continue
    const imageUrl = mediaUrl(product.imageUrl) ?? mediaUrl(r.imageUrl)
    picked.push({
      productId: product.id,
      name:      product.name,
      price:     product.price,
      ...(imageUrl !== undefined ? { imageUrl } : {}),
    })
  }
  return picked
}
