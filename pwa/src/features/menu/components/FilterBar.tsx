import { useTranslation } from 'react-i18next'
import { Chip } from '@shared/components/Chip'
import type { DietFilter } from '../types'

const DIETS: DietFilter[] = ['vegan', 'glutenFree']

interface FilterBarProps {
  diets:             readonly DietFilter[]
  onToggleDiet:      (diet: DietFilter) => void
  excludedCount:     number
  onOpenAllergens:   () => void
}

export function FilterBar({ diets, onToggleDiet, excludedCount, onOpenAllergens }: FilterBarProps) {
  const { t } = useTranslation()

  return (
    <div role="group" aria-label={t('menu.filters')} className="flex flex-wrap gap-2">
      {DIETS.map((diet) => (
        <Chip
          key={diet}
          variant="filter"
          compact
          selected={diets.includes(diet)}
          onClick={() => onToggleDiet(diet)}
        >
          {t(`menu.diet.${diet}`)}
        </Chip>
      ))}
      <Chip variant="filter" compact selected={excludedCount > 0} onClick={onOpenAllergens}>
        {excludedCount > 0
          ? t('menu.hidingAllergens', { count: excludedCount })
          : t('menu.hideAllergens')}
      </Chip>
    </div>
  )
}
