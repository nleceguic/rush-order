import { useMemo } from 'react'
import { useMenuFiltersStore } from '../store/menuFiltersStore'
import { allergenId } from '../utils/allergens'
import type { DietFilter, MenuCategory, MenuProduct } from '../types'

const DIET_TAG: Record<DietFilter, 'vegan' | 'glutenFree'> = {
  vegan:      'vegan',
  glutenFree: 'glutenFree',
}

/**
 * A dish passes a diet filter only when the restaurant tagged it, never because its allergen list
 * happens to be empty: for someone with coeliac disease a missing allergen is not a promise.
 */
export function matchesFilters(
  product:           MenuProduct,
  diets:             readonly DietFilter[],
  excludedAllergens: readonly string[],
): boolean {
  for (const diet of diets) {
    if (product.tags?.includes(DIET_TAG[diet]) !== true) return false
  }
  if (excludedAllergens.length > 0) {
    const excluded = new Set(excludedAllergens)
    if ((product.allergens ?? []).some((raw) => excluded.has(allergenId(raw)))) return false
  }
  return true
}

export function useMenuFilters(categories: MenuCategory[]) {
  const diets                = useMenuFiltersStore((s) => s.diets)
  const excludedAllergens    = useMenuFiltersStore((s) => s.excludedAllergens)
  const toggleDiet           = useMenuFiltersStore((s) => s.toggleDiet)
  const setExcludedAllergens = useMenuFiltersStore((s) => s.setExcludedAllergens)
  const clearFilters         = useMenuFiltersStore((s) => s.clear)

  const filteredCategories = useMemo(
    () => categories.map((category) => ({
      ...category,
      products: category.products.filter((p) => matchesFilters(p, diets, excludedAllergens)),
    })),
    [categories, diets, excludedAllergens],
  )

  return {
    diets,
    excludedAllergens,
    toggleDiet,
    setExcludedAllergens,
    clearFilters,
    filteredCategories,
    isFiltering: diets.length > 0 || excludedAllergens.length > 0,
  }
}
