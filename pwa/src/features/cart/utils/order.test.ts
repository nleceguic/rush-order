import { describe, expect, it } from 'vitest'
import type { CartItem } from '@shared/types'
import type { MenuProduct } from '@features/menu/types'
import type { Recommendation } from '@features/recommendations/hooks/useRecommendations'
import { buildOrderRequest, cartTotals, isAnotherRound, lineTotal, maxRedeemablePoints, pickSuggestions } from './order'

function item(productId: string, price: number, quantity: number, extra: Partial<CartItem> = {}): CartItem {
  return { key: `${productId}::`, productId, name: productId, price, quantity, modifiers: [], ...extra }
}

const MOCKUP_CART = [item('croq', 8.5, 1), item('gaz', 5.5, 1), item('pan', 3.5, 2)]

describe('lineTotal', () => {
  it('multiplies in cents', () => {
    expect(lineTotal({ price: 0.1, quantity: 3 })).toBe(0.3)
    expect(lineTotal({ price: 8.55, quantity: 3 })).toBe(25.65)
  })
})

describe('cartTotals', () => {
  it('splits the 21,00 € order of the design into 19,09 € base and 1,91 € VAT at 10 %', () => {
    expect(cartTotals(MOCKUP_CART, 0.1)).toEqual({ subtotal: 21, discount: 0, base: 19.09, vat: 1.91, total: 21 })
  })

  it('takes the points discount off before splitting out VAT, as the server does', () => {
    expect(cartTotals(MOCKUP_CART, 0.1, 2)).toEqual({ subtotal: 21, discount: 2, base: 17.27, vat: 1.73, total: 19 })
  })

  it('never discounts more than the order is worth', () => {
    expect(cartTotals([item('cana', 2.5, 1)], 0.1, 5).total).toBe(0)
  })

  it('always adds base and VAT up to the total', () => {
    for (let cents = 1; cents <= 5000; cents += 7) {
      const { base, vat, total } = cartTotals([item('x', cents / 100, 1)], 0.1)
      expect(Math.round(base * 100) + Math.round(vat * 100)).toBe(Math.round(total * 100))
    }
  })

  it('is all zeros for an empty order', () => {
    expect(cartTotals([], 0.1)).toEqual({ subtotal: 0, discount: 0, base: 0, vat: 0, total: 0 })
  })
})

describe('buildOrderRequest', () => {
  it('sends ids, quantities, options and notes, never prices', () => {
    const body = buildOrderRequest('t1', [
      item('croq', 15.5, 2, { notes: 'muy hechas', modifiers: [{ optionId: 'full', name: 'Ración', value: '12 uds', price: 7 }] }),
      item('gaz', 5.5, 1),
    ], '  traed primero el gazpacho ')

    expect(body).toEqual({
      tableId: 't1', customerId: null, source: 'QR', notes: 'traed primero el gazpacho',
      items: [
        { productId: 'croq', quantity: 2, notes: 'muy hechas', optionIds: ['full'] },
        { productId: 'gaz', quantity: 1, notes: null, optionIds: [] },
      ],
    })
  })

  it('leaves a blank note out and only sends points when some are redeemed', () => {
    expect(buildOrderRequest('t1', [item('gaz', 5.5, 1)], '   ').notes).toBeNull()
    expect(buildOrderRequest('t1', [item('gaz', 5.5, 1)], '')).not.toHaveProperty('redeemedPoints')
    expect(buildOrderRequest('t1', [item('gaz', 5.5, 1)], '', 150).redeemedPoints).toBe(150)
  })
})

describe('isAnotherRound', () => {
  it('is the first round at a table with no open order', () => {
    expect(isAnotherRound([], 0)).toBe(false)
  })

  it('is another round when the table has an open order, even one placed from another phone', () => {
    expect(isAnotherRound([{ id: 'o1' }], 0)).toBe(true)
  })

  it('trusts the server over this phone: a paid bill starts afresh', () => {
    expect(isAnotherRound([], 2)).toBe(false)
  })

  it('falls back to what this phone sent while the table cannot be read', () => {
    expect(isAnotherRound(undefined, 0)).toBe(false)
    expect(isAnotherRound(undefined, 1)).toBe(true)
  })
})

describe('pickSuggestions', () => {
  const product = (id: string, extra: Partial<MenuProduct> = {}): MenuProduct =>
    ({ id, name: `Menú ${id}`, price: 2.5, isAvailable: true, optionGroups: [], ...extra })
  const rec = (productId: string): Recommendation =>
    ({ productId, name: `API ${productId}`, price: 9, currency: 'EUR', reason: 'Va bien', confidenceScore: 1 })
  const menu = new Map([
    ['brav', product('brav', { price: 5.5 })],
    ['cana', product('cana')],
    ['croq', product('croq')],
    ['agotado', product('agotado', { isAvailable: false })],
    ['racion', product('racion', {
      optionGroups: [{ id: 'g', name: 'Ración', selection: 'single', required: true, maxSelections: null, options: [] }],
    })],
  ])

  it('drops what is already in the order, sold out, off the menu or needs a choice', () => {
    const picked = pickSuggestions(
      ['croq', 'agotado', 'racion', 'fantasma', 'brav', 'cana'].map(rec),
      [item('croq', 8.5, 1)],
      menu,
    )
    expect(picked.map((s) => s.productId)).toEqual(['brav', 'cana'])
  })

  it('shows the menu name and price, not the cached recommendation', () => {
    expect(pickSuggestions([rec('brav')], [], menu)[0]).toEqual({ productId: 'brav', name: 'Menú brav', price: 5.5 })
  })

  it('keeps to the limit', () => {
    expect(pickSuggestions(['brav', 'cana'].map(rec), [], menu, 1)).toHaveLength(1)
  })
})

describe('maxRedeemablePoints', () => {
  it('caps points at a fifth of the order, a point being a cent', () => {
    expect(maxRedeemablePoints(10_000, 21)).toBe(420)
    expect(maxRedeemablePoints(10_000, 8.55)).toBe(171)
  })

  it('never offers more than the balance', () => {
    expect(maxRedeemablePoints(100, 21)).toBe(100)
    expect(maxRedeemablePoints(0, 21)).toBe(0)
  })
})
