import type { MenuCategory, MenuProduct } from '../types'
import { ProductCard } from './ProductCard'

interface CategorySectionProps {
  category:       MenuCategory
  columns:        1 | 2
  onProductClick: (product: MenuProduct) => void
}

export function CategorySection({ category, columns, onProductClick }: CategorySectionProps) {
  if (category.products.length === 0) return null

  return (
    <section id={`cat-section-${category.id}`} className="scroll-mt-32">
      <h2 className="px-4 pt-5 pb-3 text-lg font-bold text-light-text">
        {category.emoji !== undefined && (
          <span className="mr-1.5" aria-hidden>{category.emoji}</span>
        )}
        {category.name}
      </h2>

      <div className={`px-4 grid gap-3 pb-4 ${columns === 2 ? 'grid-cols-2' : 'grid-cols-1'}`}>
        {category.products.map((p) => (
          <ProductCard key={p.id} product={p} onViewDetails={onProductClick} />
        ))}
      </div>
    </section>
  )
}
