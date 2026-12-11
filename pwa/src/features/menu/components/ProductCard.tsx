import { UtensilsCrossed } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Chip } from '@shared/components/Chip'
import { mediaUrl } from '@shared/api/baseUrl'
import { focusVisible } from '@shared/components/focus'
import { formatCurrency } from '@shared/utils/format'
import { BlurImage } from './BlurImage'
import { AddButton } from './AddButton'
import { needsChoice } from '../utils/options'
import { visibleTags } from '../utils/tags'
import type { MenuProduct } from '../types'

interface ProductCardProps {
  product: MenuProduct
  onOpen:  (product: MenuProduct) => void
}

export function ProductCard({ product, onOpen }: ProductCardProps) {
  const { t } = useTranslation()
  const soldOut = !product.isAvailable
  const tags = visibleTags(product.tags)
  const open = soldOut ? undefined : () => onOpen(product)
  // A sold-out dish is dimmed by fading its photo and greying its text. Fading the text as well
  // would take it below 4.5:1, and the guest still reads it to know what is off the menu.
  const dimPhoto = soldOut ? 'opacity-50' : ''
  const dimText  = soldOut ? 'text-light-text-muted' : ''

  const emptyPhoto = (
    <span className="flex h-24 w-24 items-center justify-center rounded-xl bg-light-image-placeholder">
      <UtensilsCrossed aria-hidden="true" className="h-8 w-8 text-light-text-faint" strokeWidth={1.5} />
    </span>
  )
  const photoUrl = mediaUrl(product.imageUrl)
  const photo = photoUrl !== undefined ? (
    <BlurImage
      src={photoUrl}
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
        <div className={`flex-none self-start ${dimPhoto}`}>{photo}</div>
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
          <div className="flex flex-wrap gap-1.5">
            {tags.map(({ tag, tone }) => (
              <Chip key={tag} variant="tag" tone={tone}>
                {t(`menu.tags.${tag}`)}
              </Chip>
            ))}
          </div>
        )}

        <h3 className={`text-15 font-semibold leading-snug ${dimText}`}>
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
          <p className={`line-clamp-2 text-13 leading-[1.4] text-light-text-muted`}>{product.description}</p>
        )}

        <div className="mt-auto flex items-center justify-between gap-2">
          <span className={`text-15 font-bold tabular-nums ${dimText}`}>{formatCurrency(product.price)}</span>
          {soldOut ? (
            <span className="inline-flex h-touch items-center text-13 font-semibold text-light-text">
              {t('menu.soldOut')}
            </span>
          ) : (
            <AddButton
              productId={product.id}
              name={product.name}
              price={product.price}
              {...(needsChoice(product) ? { onChoose: () => onOpen(product) } : {})}
            />
          )}
        </div>
      </div>
    </article>
  )
}
