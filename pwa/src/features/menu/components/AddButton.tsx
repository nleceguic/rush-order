import { Plus } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { focusVisible } from '@shared/components/focus'
import { useCartStore } from '@shared/store/cartStore'

interface AddButtonProps {
  productId: string
  name:      string
  price:     number
  onAdded?:  () => void
  // The dish needs a choice first (its portion, say): open it instead of adding a plain unit.
  onChoose?: () => void
}

/**
 * Adds one plain unit of a dish. Once the dish is in the order the button shows how many there
 * are, counting every cart line for it, including the ones customised in the detail sheet.
 */
export function AddButton({ productId, name, price, onAdded, onChoose }: AddButtonProps) {
  const { t } = useTranslation()
  const addItem  = useCartStore((s) => s.addItem)
  const quantity = useCartStore((s) =>
    s.items.reduce((sum, i) => (i.productId === productId ? sum + i.quantity : sum), 0),
  )
  const inCart = quantity > 0

  return (
    <button
      type="button"
      onClick={() => {
        if (onChoose !== undefined) {
          onChoose()
          return
        }
        addItem({ productId, name, price })
        onAdded?.()
      }}
      aria-label={onChoose !== undefined
        ? t(inCart ? 'menu.addMoreWithOptions' : 'menu.addWithOptions', { name, count: quantity })
        : inCart ? t('menu.addMore', { name, count: quantity }) : t('menu.add', { name })}
      aria-haspopup={onChoose !== undefined ? 'dialog' : undefined}
      className={[
        'inline-flex h-touch min-w-touch shrink-0 items-center justify-center rounded-pill px-2.5 font-bold tabular-nums',
        'transition-[filter,background-color] duration-150 active:scale-95',
        focusVisible,
        inCart
          ? 'bg-light-inverse text-15 text-light-inverse-text'
          : 'bg-ember text-on-ember hover:brightness-95',
      ].join(' ')}
    >
      {inCart ? quantity : <Plus aria-hidden="true" className="h-6 w-6" strokeWidth={2.5} />}
    </button>
  )
}
