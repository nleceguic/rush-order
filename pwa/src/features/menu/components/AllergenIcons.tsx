import { useTranslation } from 'react-i18next'
import { allergenId, isKnownAllergen, type KnownAllergen } from '../utils/allergens'

const EMOJI: Record<KnownAllergen, string> = {
  gluten:      '🌾',
  crustaceans: '🦐',
  eggs:        '🥚',
  fish:        '🐟',
  peanuts:     '🥜',
  soybeans:    '🫘',
  dairy:       '🥛',
  nuts:        '🌰',
  celery:      '🌿',
  mustard:     '🌻',
  sesame:      '⚪',
  sulphites:   '🍷',
  lupin:       '🌼',
  molluscs:    '🐚',
  shellfish:   '🦐',
}

interface AllergenIconsProps {
  /** As the menu sends them: free text in the restaurant's language. */
  allergens:   string[]
  showLabels?: boolean
  size?:       'sm' | 'md'
}

export function AllergenIcons({ allergens, showLabels = false, size = 'sm' }: AllergenIconsProps) {
  const { t } = useTranslation()
  if (allergens.length === 0) return null

  return (
    <div className="flex flex-wrap gap-1">
      {allergens.map((raw) => {
        const id = allergenId(raw)
        const known = isKnownAllergen(id)
        // An allergen the app does not recognise is still shown, by the name staff gave it.
        const label = known ? t(`menu.allergens.${id}`) : raw.trim()
        return (
          <span
            key={raw}
            title={label}
            className={[
              'inline-flex items-center gap-1 rounded-pill border border-tag-allergen-border bg-tag-allergen-bg font-medium text-tag-allergen-fg',
              size === 'sm' ? 'px-1.5 py-0.5 text-12' : 'px-2 py-1 text-12',
            ].join(' ')}
          >
            {known && <span role="img" aria-label={label}>{EMOJI[id]}</span>}
            {(showLabels || !known) && <span>{label}</span>}
          </span>
        )
      })}
    </div>
  )
}
