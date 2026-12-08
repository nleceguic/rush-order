import { Plus, UtensilsCrossed } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { focusVisible } from '@shared/components/focus'
import { formatCurrency } from '@shared/utils/format'
import type { Suggestion } from '../utils/order'

interface CartSuggestionsProps {
  suggestions: Suggestion[]
  onAdd:       (suggestion: Suggestion) => void
}

export function CartSuggestions({ suggestions, onAdd }: CartSuggestionsProps) {
  const { t } = useTranslation()
  if (suggestions.length === 0) return null

  return (
    <section aria-labelledby="cart-suggestions" className="flex flex-col gap-2.5 px-4 pt-5">
      <h2 id="cart-suggestions" className="text-15 font-bold">{t('cart.suggestions')}</h2>
      <ul className="scrollbar-hide -mx-4 flex gap-2.5 overflow-x-auto px-4">
        {suggestions.map((s) => (
          <li
            key={s.productId}
            className="flex w-[200px] flex-none items-center gap-2.5 rounded-xl border border-light-border bg-light-surface p-2.5"
          >
            {s.imageUrl !== undefined ? (
              <img src={s.imageUrl} alt="" className="h-12 w-12 flex-none rounded-md object-cover" loading="lazy" />
            ) : (
              <span className="flex h-12 w-12 flex-none items-center justify-center rounded-md bg-light-image-placeholder">
                <UtensilsCrossed aria-hidden="true" className="h-5 w-5 text-light-text-faint" strokeWidth={1.5} />
              </span>
            )}
            <div className="flex min-w-0 flex-1 flex-col gap-0.5">
              <span className="line-clamp-2 text-13 font-semibold">{s.name}</span>
              <span className="text-13 text-light-text-muted tabular-nums">{formatCurrency(s.price)}</span>
            </div>
            <button
              type="button"
              onClick={() => onAdd(s)}
              aria-label={t('cart.addSuggestion', { name: s.name })}
              className={`inline-flex h-touch w-touch flex-none items-center justify-center rounded-pill bg-ember text-on-ember hover:brightness-95 ${focusVisible}`}
            >
              <Plus aria-hidden="true" className="h-6 w-6" strokeWidth={2.5} />
            </button>
          </li>
        ))}
      </ul>
    </section>
  )
}
