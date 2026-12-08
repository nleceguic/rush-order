import { describe, it, expect } from 'vitest'
import { matchesFilters } from './useMenuFilters'
import type { MenuProduct } from '../types'

const dish = (over: Partial<MenuProduct>): MenuProduct => ({ id: 'p', name: 'Plato', price: 5, isAvailable: true, optionGroups: [], ...over })

describe('matchesFilters', () => {
  it('lets everything through with no filter on', () => {
    expect(matchesFilters(dish({}), [], [])).toBe(true)
  })

  it('needs the tag for a diet filter, not just an empty allergen list', () => {
    expect(matchesFilters(dish({ tags: ['glutenFree'] }), ['glutenFree'], [])).toBe(true)
    expect(matchesFilters(dish({ allergens: [] }), ['glutenFree'], [])).toBe(false)
    expect(matchesFilters(dish({ tags: ['vegan'] }), ['vegan', 'glutenFree'], [])).toBe(false)
  })

  it('hides dishes with an excluded allergen whatever its spelling', () => {
    expect(matchesFilters(dish({ allergens: ['Leche'] }), [], ['dairy'])).toBe(false)
    expect(matchesFilters(dish({ allergens: ['huevo'] }), [], ['dairy'])).toBe(true)
    expect(matchesFilters(dish({ allergens: ['cebada'] }), [], ['cebada'])).toBe(false)
  })
})
