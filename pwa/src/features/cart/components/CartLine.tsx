import { useTranslation } from 'react-i18next'
import { QuantityStepper } from '@shared/components/QuantityStepper'
import { formatCurrency } from '@shared/utils/format'
import type { CartItem } from '@shared/types'
import { lineTotal } from '../utils/order'

const MAX_PER_LINE = 50

interface CartLineProps {
  item:        CartItem
  unavailable: boolean
  onQuantity:  (quantity: number) => void
  onRemove:    () => void
}

export function CartLine({ item, unavailable, onQuantity, onRemove }: CartLineProps) {
  const { t } = useTranslation()
  const options = item.modifiers.map((m) => m.value).join(', ')

  return (
    <li className="flex items-center gap-3 border-b border-light-divider py-3">
      <div className="flex min-w-0 flex-1 flex-col gap-0.5">
        <span className="text-15 font-semibold">{item.name}</span>
        {options.length > 0 && <span className="text-13 text-light-text-muted">{options}</span>}
        {item.notes !== undefined && <span className="text-13 text-light-text-muted italic">{item.notes}</span>}
        <span className="text-13 text-light-text-muted tabular-nums">
          {t('cart.linePrice', { unit: formatCurrency(item.price), total: formatCurrency(lineTotal(item)) })}
        </span>
        {unavailable && (
          <span className="flex items-center gap-1.5 text-13 font-semibold">
            <span aria-hidden="true" className="h-2 w-2 rounded-pill bg-state-danger-dot" />
            {t('cart.soldOut')}
          </span>
        )}
      </div>
      <QuantityStepper
        value={item.quantity}
        onChange={onQuantity}
        min={1}
        max={MAX_PER_LINE}
        decreaseLabel={t('cart.decrease', { name: item.name })}
        increaseLabel={t('cart.increase', { name: item.name })}
        onRemove={onRemove}
        removeLabel={t('cart.remove', { name: item.name })}
        className="shrink-0"
      />
    </li>
  )
}
