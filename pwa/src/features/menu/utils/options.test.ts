import { describe, it, expect } from 'vitest'
import type { MenuProduct } from '../types'
import {
  initialSelection, linePrice, missingGroups, needsChoice, pickedOptions, pricingGroupId, toggleOption, unitPrice,
  type OptionSelection,
} from './options'

// Same dish and supplements as the server's pricing tests, so both sides agree on every total.
const DISH: MenuProduct = {
  id: 'steak', name: 'Plato', price: 8.5, isAvailable: true,
  optionGroups: [
    {
      id: 'size', name: 'Ración', selection: 'single', required: true, maxSelections: null,
      options: [
        { id: 'half', name: 'Media ración', supplement: 0, isAvailable: true },
        { id: 'full', name: 'Ración', supplement: 7, isAvailable: true },
      ],
    },
    {
      id: 'cook', name: 'Punto', selection: 'single', required: false, maxSelections: null,
      options: [
        { id: 'rare', name: 'Poco hecho', supplement: 0, isAvailable: true },
        { id: 'done', name: 'Hecho', supplement: 0, isAvailable: true },
      ],
    },
    {
      id: 'extras', name: 'Extras', selection: 'multiple', required: false, maxSelections: 2,
      options: [
        { id: 'egg', name: 'Huevo frito', supplement: 1.5, isAvailable: true },
        { id: 'fries', name: 'Patatas', supplement: 2.25, isAvailable: true },
        { id: 'peppers', name: 'Pimientos', supplement: 3.1, isAvailable: true },
      ],
    },
  ],
}

const pick = (ids: Record<string, string[]>): OptionSelection => ({ size: [], cook: [], extras: [], ...ids })

describe('option pricing', () => {
  it.each([
    [{ size: ['half'] }, 8.5],
    [{ size: ['full'] }, 15.5],
    [{ size: ['half'], cook: ['rare'] }, 8.5],
    [{ size: ['full'], cook: ['done'], extras: ['egg'] }, 17],
    [{ size: ['half'], extras: ['egg', 'fries'] }, 12.25],
    [{ size: ['full'], cook: ['rare'], extras: ['fries', 'peppers'] }, 20.85],
    [{ size: ['full'], extras: ['peppers', 'egg'] }, 20.1],
  ])('prices %j at %d € a unit', (ids, expected) => {
    expect(unitPrice(DISH, pick(ids))).toBe(expected)
  })

  it('multiplies by the quantity without floating point drift', () => {
    const product: MenuProduct = {
      ...DISH,
      price: 0.1,
      optionGroups: [{ ...DISH.optionGroups[2]!, options: [{ id: 'x', name: 'X', supplement: 0.2, isAvailable: true }] }],
    }
    expect(linePrice(product, { extras: ['x'] }, 3)).toBe(0.9)
    expect(linePrice(DISH, pick({ size: ['full'], extras: ['egg', 'fries'] }), 3)).toBe(57.75)
  })

  it('charges the menu price for a dish without options', () => {
    const plain: MenuProduct = { ...DISH, optionGroups: [] }
    expect(unitPrice(plain, {})).toBe(8.5)
    expect(needsChoice(plain)).toBe(false)
  })
})

describe('option selection', () => {
  it('starts required single choices on their first available option', () => {
    const product: MenuProduct = {
      ...DISH,
      optionGroups: DISH.optionGroups.map((g) =>
        g.id === 'size' ? { ...g, options: g.options.map((o) => ({ ...o, isAvailable: o.id !== 'half' })) } : g),
    }
    expect(initialSelection(DISH)).toEqual({ size: ['half'], cook: [], extras: [] })
    expect(initialSelection(product).size).toEqual(['full'])
  })

  it('replaces the pick in a single choice', () => {
    const next = toggleOption(pick({ size: ['half'] }), DISH.optionGroups[0]!, 'full')
    expect(next.size).toEqual(['full'])
  })

  it('turns extras on and off and stops at the limit', () => {
    const extras = DISH.optionGroups[2]!
    let selection = pick({})
    selection = toggleOption(selection, extras, 'egg')
    selection = toggleOption(selection, extras, 'fries')
    selection = toggleOption(selection, extras, 'peppers')
    expect(selection.extras).toEqual(['egg', 'fries'])
    selection = toggleOption(selection, extras, 'egg')
    expect(selection.extras).toEqual(['fries'])
  })

  it('lists picks in menu order and reports required groups left empty', () => {
    const selection = pick({ extras: ['fries'], cook: ['rare'] })
    expect(pickedOptions(DISH, selection).map((p) => p.option.id)).toEqual(['rare', 'fries'])
    expect(missingGroups(DISH, selection).map((g) => g.id)).toEqual(['size'])
    expect(needsChoice(DISH)).toBe(true)
  })

  it('shows full prices only in the group that sets the dish price', () => {
    expect(pricingGroupId(DISH)).toBe('size')
    expect(pricingGroupId({ ...DISH, optionGroups: DISH.optionGroups.slice(1) })).toBeUndefined()
  })
})
