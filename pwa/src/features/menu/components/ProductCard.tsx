import { UtensilsCrossed } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Chip, type ChipTone } from '@shared/components/Chip'
import { focusVisible } from '@shared/components/focus'
import { formatCurrency } from '@shared/utils/format'
import { BlurImage } from './BlurImage'
import { AddButton } from './AddButton'
import type { MenuProduct, ProductTag } from '../types'

// Only the tags the visual system has a colour for are shown on the card.
const CARD_TAGS: Partial<Record<ProductTag, ChipTone>> = {
  popular:    'popular',
  vegan:      'vegan',
  glutenFree: 'gluten-free',
}

interface ProductCardProps {
  product: MenuProduct
  onOpen:  (product: MenuProduct) => void
}

export function ProductCard({ product, onOpen }: ProductCardProps) {
  const { t } = useTranslation()
  const soldOut = !product.isAvailable
  const tags = (product.tags ?? []).filter((tag) => CARD_TAGS[tag] !== undefined)
  const open = soldOut ? undefined : () => onOpen(product)
  // Dim the dish but not the "sold out" label, which has to stay readable.
  const dim = soldOut ? 'opacity-50' : ''

  const emptyPhoto = (
    <span className="flex h-24 w-24 items-center justify-center rounded-xl bg-light-image-placeholder">
      <UtensilsCrossed aria-hidden="true" className="h-8 w-8 text-light-text-faint" strokeWidth={1.5} />
    </span>
  )
  const photo = product.imageUrl !== undefined ? (
    <BlurImage
      src={product.imageUrl}
      alt=""
      placeholder={product.imagePlaceholder}
      className="h-24 w-24 rounded-xl"
      fallback={emptyPhoto}
    />
  ) : emptyPhoto

  return (
    <article
      data-product-id={product.id}
      aria-disabled={soldOut || undefined}
      className="flex gap-3 rounded-2xl border border-light-border bg-light-surface p-3"
    >
      {open === undefined ? (
        <div className={`flex-none self-start ${dim}`}>{photo}</div>
      ) : (
        <button
          type="button"
          onClick={open}
          tabIndex={-1}
          aria-hidden="true"
          className="flex-none self-start rounded-xl"
        >
          {photo}
        </button>
      )}

      <div className="flex min-w-0 flex-1 flex-col gap-1.5">
        {tags.length > 0 && (
          <div className={`flex flex-wrap gap-1.5 ${dim}`}>
            {tags.map((tag) => (
              <Chip key={tag} variant="tag" tone={CARD_TAGS[tag] ?? 'popular'}>
                {t(`menu.tags.${tag}`)}
              </Chip>
            ))}
          </div>
        )}

        <h3 className={`text-15 font-semibold leading-snug ${dim}`}>
          {open === undefined ? (
            product.name
          ) : (
            <button
              type="button"
              onClick={open}
              aria-label={t('menu.viewDetails', { name: product.name })}
              className={`rounded-sm text-left ${focusVisible}`}
            >
              {product.name}
            </button>
          )}
        </h3>

        {product.description !== undefined && product.description !== '' && (
          <p className={`line-clamp-2 text-13 leading-[1.4] text-light-text-muted ${dim}`}>{product.description}</p>
        )}

        <div className="mt-auto flex items-center justify-between gap-2">
          <span className={`text-15 font-bold tabular-nums ${dim}`}>{formatCurrency(product.price)}</span>
          {soldOut ? (
            <span className="inline-flex h-touch items-center text-13 font-semibold text-light-text">
              {t('menu.soldOut')}
            </span>
          ) : (
            <AddButton productId={product.id} name={product.name} price={product.price} />
          )}
        </div>
      </div>
    </article>
  )
}
