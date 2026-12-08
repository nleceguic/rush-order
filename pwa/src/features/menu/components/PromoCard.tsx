import { Tag } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import type { Promotion } from '@shared/types'

interface PromoCarouselProps {
  promotions: Promotion[]
}

export function PromoCarousel({ promotions }: PromoCarouselProps) {
  const { t } = useTranslation()
  if (promotions.length === 0) return null

  return (
    <section aria-label={t('menu.promotions')} className="scrollbar-hide -mx-4 flex snap-x gap-3 overflow-x-auto px-4">
      {promotions.map((promo) => (
        <article
          key={promo.id}
          className={`flex snap-start items-start gap-3 rounded-2xl bg-ember-tint p-3 text-ember-tint-on ${
            promotions.length > 1 ? 'w-[85%] flex-none' : 'w-full'
          }`}
        >
          <Tag aria-hidden="true" className="mt-0.5 h-5 w-5 flex-none" />
          <div className="flex min-w-0 flex-col gap-0.5">
            <h2 className="text-15 font-semibold">{promo.name}</h2>
            {promo.description !== '' && <p className="text-13 leading-[1.4]">{promo.description}</p>}
          </div>
        </article>
      ))}
    </section>
  )
}
