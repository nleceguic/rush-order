import { describe, it, expect } from 'vitest'
import type { MenuCategory, MenuProduct } from '@features/menu/types'
import { planRepeat, type HistoryOrderItem } from './repeatOrder'

const croquetas: MenuProduct = {
  id: 'croq', name: 'Croquetas de jamón ibérico', price: 9, isAvailable: true,
  optionGroups: [
    {
      id: 'size', name: 'Ración', selection: 'single', required: true, maxSelections: null,
      options: [
        { id: 'half', name: 'Media ración', supplement: 0, isAvailable: true },
        { id: 'full', name: 'Ración', supplement: 7.5, isAvailable: true },
      ],
    },
    {
      id: 'extras', name: 'Extras', selection: 'multiple', required: false, maxSelections: 2,
      options: [
        { id: 'alioli', name: 'Alioli', supplement: 0.8, isAvailable: true },
        { id: 'brava', name: 'Brava', supplement: 0.6, isAvailable: false },
      ],
    },
  ],
}
const pan: MenuProduct = { id: 'pan', name: 'Pan con tomate', price: 3.5, isAvailable: true, optionGroups: [] }
const flan: MenuProduct = { id: 'flan', name: 'Flan', price: 4, isAvailable: false, optionGroups: [] }
const MENU: MenuCategory[] = [{ id: 'c', name: 'Carta', displayOrder: 0, products: [croquetas, pan, flan] }]

const line = (over: Partial<HistoryOrderItem>): HistoryOrderItem => ({
  productId: 'pan', name: 'Pan', quantity: 1, unitPrice: 3, notes: null, modifiers: [], optionIds: [], ...over,
})

describe('planRepeat', () => {
  it('orders the same dishes and options again at today’s prices and names', () => {
    const plan = planRepeat([
      line({ productId: 'croq', name: 'Croquetas', quantity: 2, unitPrice: 16.3, notes: 'Bien doradas', optionIds: ['alioli', 'full'] }),
      line({ productId: 'pan', name: 'Pan tostado', quantity: 3 }),
    ], MENU)

    expect(plan.skipped).toEqual([])
    expect(plan.lines).toEqual([
      {
        productId: 'croq', name: 'Croquetas de jamón ibérico', price: 17.3, quantity: 2, notes: 'Bien doradas',
        modifiers: [
          { optionId: 'full', name: 'Ración', value: 'Ración', price: 7.5 },
          { optionId: 'alioli', name: 'Extras', value: 'Alioli', price: 0.8 },
        ],
      },
      { productId: 'pan', name: 'Pan con tomate', price: 3.5, quantity: 3, modifiers: [] },
    ])
  })

  it('leaves out what cannot be made as it was, and says why', () => {
    const plan = planRepeat([
      line({ productId: 'gone', name: 'Pulpo' }),
      line({ productId: 'flan', name: 'Flan' }),
      line({ productId: 'croq', optionIds: ['half', 'brava'] }),
      line({ productId: 'croq', optionIds: ['half', 'deleted'] }),
      line({ productId: 'croq', optionIds: [] }),
      line({ productId: 'croq', optionIds: ['half', 'full'] }),
    ], MENU)

    expect(plan.lines).toEqual([])
    expect(plan.skipped.map((s) => s.reason)).toEqual(['gone', 'soldOut', 'optionGone', 'optionGone', 'needsChoice', 'optionGone'])
    expect(plan.skipped[0]?.name).toBe('Pulpo')
  })
})
