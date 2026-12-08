import { useTranslation } from 'react-i18next'
import { focusVisible } from '@shared/components/focus'
import { formatCurrency } from '@shared/utils/format'
import { useTableOrders } from '@features/cart/hooks/useTableOrders'
import { shortOrderNumber } from '../utils/status'

/** What the table has ordered so far, every round of the open bill, folded away by default. */
export function OrderSummary({ tableId }: { tableId: string }) {
  const { t } = useTranslation()
  const rounds = useTableOrders(tableId)

  if (rounds.isError) {
    return (
      <div className="flex items-center justify-between gap-3 rounded-2xl border border-light-border bg-light-surface px-4 py-3.5 text-14">
        <span className="text-light-text-muted">{t('tracking.summary.error')}</span>
        <button
          type="button"
          onClick={() => { void rounds.refetch() }}
          className={`min-h-touch font-semibold text-ember-text underline ${focusVisible}`}
        >
          {t('tracking.summary.retry')}
        </button>
      </div>
    )
  }
  if (rounds.data === undefined || rounds.data.length === 0) return null

  const orders = rounds.data
  const dishes = orders.reduce((n, o) => n + o.items.reduce((m, i) => m + i.quantity, 0), 0)
  const total  = orders.reduce((sum, o) => sum + o.total, 0)

  return (
    <details className="group rounded-2xl border border-light-border bg-light-surface px-4">
      <summary className={`flex min-h-[52px] cursor-pointer items-center justify-between gap-3 text-15 font-semibold ${focusVisible}`}>
        <span>{t('tracking.summary.dishes', { count: dishes })}</span>
        <span className="tabular-nums">{formatCurrency(total)}</span>
      </summary>
      <div className="flex flex-col gap-3.5 pb-3.5">
        {orders.map((order, i) => (
          <section key={order.id} className="flex flex-col gap-2">
            {orders.length > 1 && (
              <h3 className="text-13 font-semibold text-light-text">
                {t('tracking.summary.round', { round: i + 1, number: shortOrderNumber(order.orderNumber) })}
              </h3>
            )}
            <ul className="flex flex-col gap-2 text-14 text-light-text-muted">
              {order.items.map((item) => (
                <li key={item.id}>
                  {item.quantity}× {item.name}
                  {item.modifiers.length > 0 && <span className="text-13"> · {item.modifiers.join(', ')}</span>}
                </li>
              ))}
            </ul>
          </section>
        ))}
      </div>
    </details>
  )
}
