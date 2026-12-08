import { sectionId } from '../hooks/useCategoryScroll'
import { ProductCard } from './ProductCard'
import type { MenuCategory, MenuProduct } from '../types'

interface CategorySectionProps {
  category:      MenuCategory
  onOpenProduct: (product: MenuProduct) => void
}

export function CategorySection({ category, onOpenProduct }: CategorySectionProps) {
  const headingId = `${sectionId(category.id)}-title`

  return (
    <section
      id={sectionId(category.id)}
      aria-labelledby={headingId}
      tabIndex={-1}
      className="flex flex-col gap-3 outline-hidden"
    >
      <h2 id={headingId} className="mt-2 text-20 font-bold tracking-tight">{category.name}</h2>
      {category.products.map((product) => (
        <ProductCard key={product.id} product={product} onOpen={onOpenProduct} />
      ))}
    </section>
  )
}
