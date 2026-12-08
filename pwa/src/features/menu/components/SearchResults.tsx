import { useTranslation } from 'react-i18next'
import { ProductCard } from './ProductCard'
import type { SearchGroup } from '../hooks/useMenuSearch'
import type { MenuProduct } from '../types'

interface SearchResultsProps {
  groups:        SearchGroup[]
  query:         string
  onOpenProduct: (product: MenuProduct) => void
}

export function SearchResults({ groups, query, onOpenProduct }: SearchResultsProps) {
  const { t } = useTranslation()

  if (groups.length === 0) {
    return (
      <p role="status" className="py-16 text-center text-15 text-light-text-muted">
        {t('menu.searchEmpty', { query })}
      </p>
    )
  }

  return (
    <div className="flex flex-col gap-3">
      {groups.map((group) => (
        <section key={group.categoryId} aria-label={group.categoryName} className="flex flex-col gap-3">
          <h2 className="mt-2 text-13 font-semibold tracking-caps text-light-text-muted uppercase">
            {group.categoryName}
          </h2>
          {group.products.map((product) => (
            <ProductCard key={product.id} product={product} onOpen={onOpenProduct} />
          ))}
        </section>
      ))}
    </div>
  )
}
