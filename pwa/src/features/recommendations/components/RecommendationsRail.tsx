import { UtensilsCrossed } from 'lucide-react'
import { AddButton } from '@features/menu/components/AddButton'
import { formatCurrency } from '@shared/utils/format'
import type { Recommendation } from '../hooks/useRecommendations'

interface RecommendationsRailProps {
  title:           string
  recommendations: Recommendation[]
  onAdd?:          (recommendation: Recommendation) => void
}

// Shared by the dish detail and the cart: same card and the same quick add as the menu.
export function RecommendationsRail({ title, recommendations, onAdd }: RecommendationsRailProps) {
  if (recommendations.length === 0) return null

  return (
    <section aria-label={title}>
      <h2 className="mb-2 px-5 text-13 font-semibold tracking-caps text-light-text-muted uppercase">{title}</h2>
      <ul className="scrollbar-hide flex snap-x gap-3 overflow-x-auto px-5 pb-1">
        {recommendations.map((recommendation) => (
          <li
            key={recommendation.productId}
            className="flex w-36 flex-none snap-start flex-col overflow-hidden rounded-2xl border border-light-border bg-light-surface"
          >
            {recommendation.imageUrl !== undefined ? (
              <img src={recommendation.imageUrl} alt="" className="h-20 w-full object-cover" loading="lazy" />
            ) : (
              <span className="flex h-20 w-full items-center justify-center bg-light-image-placeholder">
                <UtensilsCrossed aria-hidden="true" className="h-6 w-6 text-light-text-faint" strokeWidth={1.5} />
              </span>
            )}
            <div className="flex flex-1 flex-col gap-1 p-2.5">
              <p className="truncate text-12 font-medium text-ember-text">{recommendation.reason}</p>
              <p className="line-clamp-2 min-h-[2.5em] text-13 leading-tight font-semibold">{recommendation.name}</p>
              <div className="mt-auto flex items-center justify-between gap-1">
                <span className="text-14 font-bold tabular-nums">{formatCurrency(recommendation.price)}</span>
                <AddButton
                  productId={recommendation.productId}
                  name={recommendation.name}
                  price={recommendation.price}
                  onAdded={() => onAdd?.(recommendation)}
                />
              </div>
            </div>
          </li>
        ))}
      </ul>
    </section>
  )
}
