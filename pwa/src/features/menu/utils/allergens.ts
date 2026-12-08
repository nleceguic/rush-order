import type { MenuCategory } from '../types'

// The fourteen allergens EU law requires on a menu, plus "shellfish", which restaurants often
// write instead of naming crustaceans and molluscs apart.
export const KNOWN_ALLERGENS = [
  'gluten', 'crustaceans', 'eggs', 'fish', 'peanuts', 'soybeans', 'dairy', 'nuts',
  'celery', 'mustard', 'sesame', 'sulphites', 'lupin', 'molluscs', 'shellfish',
] as const

export type KnownAllergen = (typeof KNOWN_ALLERGENS)[number]

// Staff type allergens as free text, in Spanish or English, so the same allergen arrives under
// several spellings. Everything is compared without accents and in lower case.
const SYNONYMS: Record<string, KnownAllergen> = {
  gluten: 'gluten',
  crustaceos: 'crustaceans', crustaceo: 'crustaceans', crustaceans: 'crustaceans',
  huevo: 'eggs', huevos: 'eggs', egg: 'eggs', eggs: 'eggs',
  pescado: 'fish', fish: 'fish',
  cacahuete: 'peanuts', cacahuetes: 'peanuts', mani: 'peanuts', peanut: 'peanuts', peanuts: 'peanuts',
  soja: 'soybeans', soy: 'soybeans', soya: 'soybeans', soybeans: 'soybeans',
  leche: 'dairy', lacteos: 'dairy', lactosa: 'dairy', milk: 'dairy', dairy: 'dairy',
  'frutos secos': 'nuts', 'frutos de cascara': 'nuts', nuts: 'nuts',
  apio: 'celery', celery: 'celery',
  mostaza: 'mustard', mustard: 'mustard',
  sesamo: 'sesame', sesame: 'sesame',
  sulfitos: 'sulphites', sulphites: 'sulphites', sulfites: 'sulphites',
  altramuces: 'lupin', altramuz: 'lupin', lupin: 'lupin',
  moluscos: 'molluscs', molluscs: 'molluscs',
  mariscos: 'shellfish', marisco: 'shellfish', shellfish: 'shellfish',
}

function normalize(raw: string): string {
  return raw.normalize('NFD').replace(/\p{Diacritic}/gu, '').trim().toLowerCase()
}

/** One id per allergen however staff spelled it; unknown allergens keep their own text. */
export function allergenId(raw: string): string {
  const key = normalize(raw)
  return SYNONYMS[key] ?? key
}

export function isKnownAllergen(id: string): id is KnownAllergen {
  return (KNOWN_ALLERGENS as readonly string[]).includes(id)
}

export interface AllergenOption {
  id:    string
  // Shown as is when the allergen is not one the app has a translation for.
  raw:   string
}

/** The allergens that actually appear on this menu, known ones first in their legal order. */
export function allergensOnMenu(categories: MenuCategory[]): AllergenOption[] {
  const found = new Map<string, string>()
  for (const category of categories) {
    for (const product of category.products) {
      for (const raw of product.allergens ?? []) {
        const id = allergenId(raw)
        if (id !== '' && !found.has(id)) found.set(id, raw.trim())
      }
    }
  }

  const order = (id: string) => {
    const i = (KNOWN_ALLERGENS as readonly string[]).indexOf(id)
    return i === -1 ? KNOWN_ALLERGENS.length : i
  }
  return [...found.entries()]
    .map(([id, raw]) => ({ id, raw }))
    .sort((a, b) => order(a.id) - order(b.id) || a.raw.localeCompare(b.raw))
}
