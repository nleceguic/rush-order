import { useEffect, useId, useRef, useState } from 'react'
import { UtensilsCrossed, X } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { mediaUrl } from '@shared/api/baseUrl'
import { Button } from '@shared/components/Button'
import { Chip } from '@shared/components/Chip'
import { IconButton } from '@shared/components/IconButton'
import { QuantityStepper } from '@shared/components/QuantityStepper'
import { Sheet, SheetTitle } from '@shared/components/Sheet'
import { toast } from '@shared/components/Toast'
import { useCartStore } from '@shared/store/cartStore'
import { formatCurrency } from '@shared/utils/format'
import { allergenId, isKnownAllergen } from '../utils/allergens'
import {
  initialSelection, linePrice, missingGroups, pickedOptions, pricingGroupId, toggleOption, unitPrice,
  type OptionSelection,
} from '../utils/options'
import { visibleTags } from '../utils/tags'
import { BlurImage } from './BlurImage'
import { OptionGroupField } from './OptionGroupField'
import type { MenuProduct } from '../types'

// The server keeps kitchen notes to the same length.
const KITCHEN_NOTE_MAX = 140
// The server takes at most 50 of one dish per line.
const MAX_QUANTITY = 50
const ADDED_TOAST_MS = 2500

interface ProductDetailSheetProps {
  /** The dish to show; null closes the sheet. */
  product: MenuProduct | null
  onClose: () => void
}

/** A dish in full, with its options, a note for the kitchen and how many to add. */
export function ProductDetailSheet({ product, onClose }: ProductDetailSheetProps) {
  // Keep the last dish while the sheet slides away, so it does not empty out as it closes.
  const [shown, setShown] = useState(product)
  // Each opening starts afresh (menu price, one unit, no note), even for the dish just closed.
  const [opening, setOpening] = useState({ open: product !== null, count: 0 })
  if (product !== null && product !== shown) setShown(product)
  if ((product !== null) !== opening.open) {
    setOpening({ open: product !== null, count: opening.count + (product !== null ? 1 : 0) })
  }

  if (shown === null) return null
  return <DishSheet key={`${shown.id}:${opening.count}`} product={shown} open={product !== null} onClose={onClose} />
}

interface DishSheetProps {
  product: MenuProduct
  open:    boolean
  onClose: () => void
}

function DishSheet({ product, open, onClose }: DishSheetProps) {
  const { t } = useTranslation()
  const addItem = useCartStore((s) => s.addItem)
  const [selection, setSelection] = useState<OptionSelection>(() => initialSelection(product))
  const [quantity, setQuantity] = useState(1)
  const [note, setNote] = useState('')
  const groupRefs = useRef(new Map<string, HTMLFieldSetElement>())
  const idBase = useId()
  const noteCountId = useId()

  // Options or the dish itself can sell out while the sheet is open; drop picks that went.
  useEffect(() => {
    setSelection((current) => {
      const next = { ...initialSelection(product), ...current }
      for (const group of product.optionGroups) {
        next[group.id] = (next[group.id] ?? []).filter((id) => group.options.some((o) => o.id === id && o.isAvailable))
      }
      return next
    })
  }, [product])

  const missing = missingGroups(product, selection)
  const total = linePrice(product, selection, quantity)
  const pricing = pricingGroupId(product)
  const tags = visibleTags(product.tags)
  const photoUrl = mediaUrl(product.imageUrl)
  const allergens = product.allergens ?? []

  const add = () => {
    const firstMissing = missing[0]
    if (firstMissing !== undefined) {
      groupRefs.current.get(firstMissing.id)?.focus()
      return
    }
    const trimmed = note.trim()
    addItem({
      productId: product.id,
      name:      product.name,
      price:     unitPrice(product, selection),
      quantity,
      modifiers: pickedOptions(product, selection).map(({ group, option }) => ({
        optionId: option.id,
        name:     group.name,
        value:    option.name,
        price:    option.supplement,
      })),
      ...(trimmed.length > 0 ? { notes: trimmed } : {}),
    })
    toast.info(t('menu.product.added', { count: quantity, name: product.name }), ADDED_TOAST_MS)
    onClose()
  }

  const addLabel = !product.isAvailable
    ? t('menu.soldOut')
    : missing[0] !== undefined
      ? t('menu.product.choose', { group: missing[0].name })
      : t('menu.product.add', { total: formatCurrency(total) })

  const emptyPhoto = (
    <span className="flex h-full w-full items-center justify-center bg-light-image-placeholder">
      <UtensilsCrossed aria-hidden="true" className="h-14 w-14 text-light-text-faint" strokeWidth={1.25} />
    </span>
  )

  return (
    <Sheet
      open={open}
      onOpenChange={(next) => { if (!next) onClose() }}
      variant="media"
      footer={
        <div className="flex items-center gap-3">
          <QuantityStepper
            value={quantity}
            onChange={setQuantity}
            min={1}
            max={MAX_QUANTITY}
            decreaseLabel={t('menu.product.decrease')}
            increaseLabel={t('menu.product.increase')}
          />
          <Button size={56} className="flex-1 tabular-nums" disabled={!product.isAvailable} onClick={add}>
            {addLabel}
          </Button>
        </div>
      }
    >
      <div className="relative h-[240px] shrink-0">
        {photoUrl !== undefined ? (
          <BlurImage
            src={photoUrl}
            alt=""
            placeholder={product.imagePlaceholder}
            className="h-full w-full"
            fallback={emptyPhoto}
          />
        ) : emptyPhoto}
        <IconButton
          aria-label={t('action.close')}
          onClick={onClose}
          className="absolute left-4 top-4 border-0 shadow-md"
        >
          <X aria-hidden="true" className="h-5 w-5" strokeWidth={2} />
        </IconButton>
      </div>

      <div className="flex flex-col gap-[22px] p-5">
        <div className="flex flex-col gap-2">
          {tags.length > 0 && (
            <div className="flex flex-wrap gap-1.5">
              {tags.map(({ tag, tone }) => (
                <Chip key={tag} variant="tag" tone={tone}>{t(`menu.tags.${tag}`)}</Chip>
              ))}
            </div>
          )}
          <SheetTitle className="text-24 font-bold tracking-[-0.01em]">{product.name}</SheetTitle>
          {(product.description ?? '') !== '' && (
            <p className="text-15 leading-[1.5] text-light-text-muted">{product.description}</p>
          )}
        </div>

        {allergens.length > 0 && (
          <section aria-labelledby={`${idBase}-allergens`} className="flex flex-col gap-2.5">
            <h3 id={`${idBase}-allergens`} className="text-13 font-semibold uppercase tracking-[0.06em] text-light-text-muted">
              {t('menu.product.allergens')}
            </h3>
            <ul className="flex flex-wrap gap-2">
              {allergens.map((raw) => {
                const id = allergenId(raw)
                return (
                  <li key={raw}>
                    <Chip variant="tag" tone="allergen" className="px-3 py-1.5 text-13">
                      {isKnownAllergen(id) ? t(`menu.allergens.${id}`) : raw.trim()}
                    </Chip>
                  </li>
                )
              })}
            </ul>
          </section>
        )}

        {product.optionGroups.map((group) => (
          <OptionGroupField
            key={group.id}
            ref={(el) => {
              if (el === null) groupRefs.current.delete(group.id)
              else groupRefs.current.set(group.id, el)
            }}
            group={group}
            picked={selection[group.id] ?? []}
            basePrice={group.id === pricing ? product.price : undefined}
            onToggle={(optionId) => setSelection((s) => toggleOption(s, group, optionId))}
          />
        ))}

        <div className="flex flex-col gap-2">
          <label htmlFor={`${idBase}-note`} className="text-13 font-semibold uppercase tracking-[0.06em] text-light-text-muted">
            {t('menu.product.note')}
          </label>
          <textarea
            id={`${idBase}-note`}
            rows={2}
            maxLength={KITCHEN_NOTE_MAX}
            value={note}
            onChange={(e) => setNote(e.target.value)}
            placeholder={t('menu.product.notePlaceholder')}
            aria-describedby={noteCountId}
            className={[
              'resize-none rounded-lg border border-light-border-strong bg-light-surface px-3.5 py-3 text-16 text-light-text',
              'placeholder:text-light-text-faint',
              'focus:border-ember focus:outline-hidden focus:ring-3 focus:ring-ember-ring',
            ].join(' ')}
          />
          <p id={noteCountId} className="self-end text-12 tabular-nums text-light-text-muted">
            <span aria-hidden="true">{note.length}/{KITCHEN_NOTE_MAX}</span>
            <span className="sr-only">{t('menu.product.noteCount', { count: note.length, max: KITCHEN_NOTE_MAX })}</span>
          </p>
        </div>
      </div>
    </Sheet>
  )
}
