export type ProductTag =
  | 'new' | 'popular' | 'vegetarian' | 'vegan' | 'spicy' | 'glutenFree' | 'dairyFree'

export type AllergenKey =
  | 'gluten' | 'crustaceans' | 'eggs' | 'fish' | 'peanuts' | 'soybeans'
  | 'dairy'  | 'nuts'        | 'celery' | 'mustard' | 'sesame' | 'sulphites'
  | 'lupin'  | 'molluscs'

export type DietFilter = 'vegetarian' | 'vegan' | 'glutenFree' | 'dairyFree' | 'spicy'

export interface VariantOption {
  id:            string
  name:          string
  priceModifier: number
}

export interface VariantGroup {
  id:       string
  name:     string
  required: boolean
  options:  VariantOption[]
}

export interface ExtraOption {
  id:    string
  name:  string
  price: number
}

export interface ExtraGroup {
  id:             string
  name:           string
  maxSelections?: number
  options:        ExtraOption[]
}

export interface NutritionInfo {
  calories?: number
  protein?:  number
  carbs?:    number
  fat?:      number
}

export interface MenuProduct {
  id:               string
  name:             string
  description?:     string
  price:            number
  imageUrl?:        string
  imagePlaceholder?: string
  isAvailable:      boolean
  tags?:            ProductTag[]
  allergens?:       AllergenKey[]
  nutrition?:       NutritionInfo
  variants?:        VariantGroup[]
  extras?:          ExtraGroup[]
}

export interface MenuCategory {
  id:           string
  name:         string
  emoji?:       string
  displayOrder: number
  products:     MenuProduct[]
}

export interface QRData {
  restaurantId:          string
  tableId:               string
  name:                  string
  restaurantName:        string
  coverImageUrl?:        string
  logoUrl?:              string
  welcomeMessage?:       string
  /** One line under the restaurant name; null when the restaurant has none. */
  description:           string | null
  /** IANA zone the kitchen hours are in, e.g. Europe/Madrid. */
  timezone:              string
  /** Local HH:mm. A closing time before the opening time means it closes after midnight. */
  kitchenOpensAt:        string
  kitchenClosesAt:       string
  availableLocales:      string[]
  onlinePaymentEnabled?: boolean
  /** VAT as a fraction between 0 and 1: 0.10 means 10 %, never 10. */
  vatRate?:              number
  upsellingEnabled?:     boolean
  sessionToken:          string
  sessionExpiresAt:      string
}

export interface SelectedOptions {
  variants: Record<string, string>
  extras:   Record<string, string[]>
  notes?:   string
  quantity: number
}
