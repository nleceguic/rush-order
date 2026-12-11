export type ProductTag =
  | 'new' | 'popular' | 'vegetarian' | 'vegan' | 'spicy' | 'glutenFree' | 'dairyFree'

// The diet filters the menu offers. Each one only lets through dishes the restaurant tagged.
export type DietFilter = 'vegan' | 'glutenFree'

// The server prices the options again when the order arrives; these figures are for display.
export interface ProductOption {
  id:          string
  name:        string
  /** Added to the dish price per unit; never negative. */
  supplement:  number
  isAvailable: boolean
}

export interface ProductOptionGroup {
  id:            string
  name:          string
  /** single: pick one (portion, how the meat is cooked); multiple: any number up to maxSelections. */
  selection:     'single' | 'multiple'
  required:      boolean
  maxSelections: number | null
  options:       ProductOption[]
}

export interface MenuProduct {
  id:               string
  name:             string
  description?:     string
  price:            number
  /** A full address or a path on the API; read it through mediaUrl. */
  imageUrl?:        string | null
  imagePlaceholder?: string
  isAvailable:      boolean
  tags?:            ProductTag[]
  /** Free text as staff typed it ("leche", "Gluten"); compare through allergenId. */
  allergens?:       string[]
  optionGroups:     ProductOptionGroup[]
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
