import { useTranslation } from 'react-i18next'
import { focusVisible } from '@shared/components/focus'
import { useCartStore } from '@shared/store/cartStore'
import { formatCurrency } from '@shared/utils/format'

interface CartBarProps {
  hidden:  boolean
  onClick: () => void
}

/** Floats over the menu once the order has something in it. */
export function CartBar({ hidden, onClick }: CartBarProps) {
  const { t } = useTranslation()
  const count = useCartStore((s) => s.items.reduce((n, i) => n + i.quantity, 0))
  const total = useCartStore((s) => s.items.reduce((sum, i) => sum + i.price * i.quantity, 0))

  if (count === 0 || hidden) return null

  const totalText = formatCurrency(total)
  return (
    <div className="pointer-events-none fixed inset-x-0 bottom-0 z-30 mx-auto max-w-md px-4 pb-[max(1.25rem,env(safe-area-inset-bottom))]">
      <button
        type="button"
        onClick={onClick}
        aria-label={t('menu.cartBar.aria', { count, total: totalText })}
        className={`pointer-events-auto flex h-[60px] w-full items-center gap-3 rounded-2xl bg-light-inverse px-[18px] text-light-inverse-text shadow-xl ${focusVisible}`}
      >
        <span className="flex h-7 min-w-7 items-center justify-center rounded-pill bg-ember px-1.5 text-14 font-bold text-on-ember tabular-nums">
          {count}
        </span>
        <span className="flex-1 text-left text-16 font-semibold">{t('menu.cartBar.label')}</span>
        <span className="text-16 font-bold tabular-nums">{totalText}</span>
      </button>
    </div>
  )
}
