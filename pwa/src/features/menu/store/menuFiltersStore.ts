import { create } from 'zustand'
import { persist, createJSONStorage } from 'zustand/middleware'
import type { DietFilter } from '../types'

interface MenuFiltersState {
  diets:             DietFilter[]
  /** Allergen ids, as allergenId gives them, whose dishes the guest does not want to see. */
  excludedAllergens: string[]

  toggleDiet:           (diet: DietFilter) => void
  setExcludedAllergens: (ids: string[]) => void
  clear:                () => void
}

// Kept for the browser session, like the cart: going to a dish and back, or reloading, keeps
// the guest's filters, and a new visit starts clean.
export const useMenuFiltersStore = create<MenuFiltersState>()(
  persist(
    (set) => ({
      diets:             [],
      excludedAllergens: [],

      toggleDiet: (diet) =>
        set((s) => ({
          diets: s.diets.includes(diet) ? s.diets.filter((d) => d !== diet) : [...s.diets, diet],
        })),
      setExcludedAllergens: (ids) => set({ excludedAllergens: ids }),
      clear:                () => set({ diets: [], excludedAllergens: [] }),
    }),
    {
      name:    'rush-order-menu-filters',
      storage: createJSONStorage(() => sessionStorage),
    },
  ),
)
