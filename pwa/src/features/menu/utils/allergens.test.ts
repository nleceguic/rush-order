import { describe, it, expect } from 'vitest'
import { allergenId, allergensOnMenu } from './allergens'
import type { MenuCategory } from '../types'

describe('allergenId', () => {
  it('folds Spanish, English, case and accents into one id', () => {
    expect(allergenId('Leche')).toBe('dairy')
    expect(allergenId('lácteos')).toBe('dairy')
    expect(allergenId('milk')).toBe('dairy')
    expect(allergenId(' Sésamo ')).toBe('sesame')
    expect(allergenId('huevo')).toBe('eggs')
  })

  it('keeps allergens it does not know under their own text', () => {
    expect(allergenId('Cebada')).toBe('cebada')
  })
})

describe('allergensOnMenu', () => {
  it('lists each allergen on the menu once, known ones in legal order first', () => {
    const categories: MenuCategory[] = [{
      id: 'c', name: 'Entrantes', displayOrder: 0,
      products: [
        { id: 'a', name: 'Croquetas', price: 8.5, isAvailable: true, allergens: ['leche', 'gluten', 'huevo'], optionGroups: [] },
        { id: 'b', name: 'Cerveza',   price: 3,   isAvailable: true, allergens: ['Gluten', 'cebada'], optionGroups: [] },
      ],
    }]

    expect(allergensOnMenu(categories).map((a) => a.id)).toEqual(['gluten', 'eggs', 'dairy', 'cebada'])
  })
})
