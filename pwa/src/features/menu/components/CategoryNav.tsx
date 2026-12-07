import type { RefObject } from 'react'
import { useTranslation } from 'react-i18next'
import { Chip } from '@shared/components/Chip'
import { chipId } from '../hooks/useCategoryScroll'
import type { MenuCategory } from '../types'

interface CategoryNavProps {
  categories: MenuCategory[]
  activeId:   string | null
  navRef:     RefObject<HTMLElement | null>
  onSelect:   (id: string) => void
}

export function CategoryNav({ categories, activeId, navRef, onSelect }: CategoryNavProps) {
  const { t } = useTranslation()

  return (
    <nav
      ref={navRef}
      aria-label={t('menu.categories')}
      className="scrollbar-hide relative -mx-4 flex gap-2 overflow-x-auto px-4"
    >
      {categories.map((category) => (
        <Chip
          key={category.id}
          variant="filter"
          selected={category.id === activeId}
          onClick={() => onSelect(category.id)}
          id={chipId(category.id)}
          className="whitespace-nowrap"
        >
          {category.name}
        </Chip>
      ))}
    </nav>
  )
}
