import { useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { apiClient } from '@shared/api/axios'
import { ENDPOINTS } from '@shared/api/endpoints'
import { Button } from '@shared/components/Button'
import { toast } from '@shared/components/Toast'
import { useCartStore } from '@shared/store/cartStore'
import { useTableSessionStore } from '@shared/store/tableSessionStore'
import { Spinner } from '@shared/components/Spinner'
import { formatCurrency, formatDate } from '@shared/utils/format'
import type { MenuCategory } from '@features/menu/types'
import { planRepeat, type HistoryOrderItem } from './utils/repeatOrder'

interface HistoryOrder {
  id:             string
  orderNumber:    string
  restaurantId:   string
  restaurantName: string
  createdAt:      string
  total:          number
  status:         string
  items:          HistoryOrderItem[]
}

const STATUS_LABEL: Record<string, string> = {
  Pending: 'Pendiente', Confirmed: 'Confirmado', Preparing: 'En preparación', Ready: 'Listo',
  Served: 'Servido', Paid: 'Pagado', Cancelled: 'Cancelado',
}

const STATUS_COLOR: Record<string, string> = {
  Served:    'bg-tag-vegan-bg text-tag-vegan-fg',
  Paid:      'bg-ember-tint text-ember-tint-on',
  Cancelled: 'bg-light-danger-tint text-light-danger',
}

function StatusPill({ status }: { status: string }) {
  const cls = STATUS_COLOR[status] ?? 'bg-light-divider text-light-text-muted'
  return (
    <span className={`text-xs font-semibold px-2 py-0.5 rounded-full ${cls}`}>
      {STATUS_LABEL[status] ?? status}
    </span>
  )
}

export default function OrderHistoryPage() {
  const { t, i18n } = useTranslation()
  const navigate     = useNavigate()
  const queryClient  = useQueryClient()
  const addItem      = useCartStore((s) => s.addItem)
  const cartRestaurant = useCartStore((s) => s.restaurantId)
  const tableQr      = useTableSessionStore((s) => s.qrCode)
  const [expanded,  setExpanded]  = useState<string | null>(null)
  const [repeating, setRepeating] = useState<string | null>(null)

  const { data: orders, isLoading, isError, isFetching, refetch } = useQuery<HistoryOrder[]>({
    queryKey: ['order-history'],
    queryFn:  async () => {
      const { data } = await apiClient.get<HistoryOrder[]>(ENDPOINTS.profile.history)
      return data
    },
    staleTime: 2 * 60 * 1000,
  })

  // A past order can only be ordered again from a table of the same restaurant: that is
  // where the kitchen is, and the menu there says what can still be made.
  const repeatBlocker = (order: HistoryOrder): string | undefined => {
    if (tableQr === null) return t('profile.history.repeatNeedsTable')
    if (cartRestaurant !== order.restaurantId) {
      return t('profile.history.repeatOtherRestaurant', { restaurant: order.restaurantName })
    }
    return undefined
  }

  const handleRepeat = async (order: HistoryOrder) => {
    if (repeating !== null || tableQr === null) return
    setRepeating(order.id)
    const locale = i18n.resolvedLanguage ?? 'es'
    try {
      // Same key and address as the menu screen, so a menu it already loaded is reused.
      const menu = await queryClient.fetchQuery({
        queryKey:  ['menu', tableQr, locale],
        queryFn:   async () => {
          const { data } = await apiClient.get<{ categories: MenuCategory[] }>(
            `${ENDPOINTS.menu.public(tableQr)}?locale=${locale}`,
          )
          return data
        },
        staleTime: 30 * 1000,
      })
      const plan = planRepeat(order.items, menu.categories)

      for (const line of plan.lines) addItem(line)
      if (plan.skipped.length > 0) {
        toast.warning(t('profile.history.repeatSkipped', {
          dishes: plan.skipped.map((s) => `${s.name} (${t(`profile.history.skip.${s.reason}`)})`).join(', '),
        }), 6000)
      }
      if (plan.lines.length > 0) {
        const count = plan.lines.reduce((n, l) => n + l.quantity, 0)
        toast.info(t('profile.history.repeated', { count }), 2500)
        void navigate(`/menu/${tableQr}/order`)
      }
    } catch {
      toast.error(t('profile.history.repeatFailed'))
    } finally {
      setRepeating(null)
    }
  }

  return (
    <div className="min-h-screen bg-light-bg">
      <header className="sticky top-0 z-20 bg-light-surface border-b px-4 py-3 flex items-center gap-3 shadow-xs">
        <Link to="/profile" aria-label="Volver">
          <svg className="h-6 w-6 text-light-text-muted" viewBox="0 0 24 24" fill="none" stroke="currentColor">
            <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2} d="M15 19l-7-7 7-7" />
          </svg>
        </Link>
        <h1 className="text-base font-bold text-light-text">Historial de pedidos</h1>
      </header>

      <main className="max-w-md mx-auto px-4 py-4 space-y-3">
        {isLoading && (
          <div className="flex justify-center py-12"><Spinner size="lg" /></div>
        )}

        {isError && (
          <div role="alert" className="flex flex-col items-center gap-3 py-16 text-center">
            <p className="font-semibold text-light-text">{t('profile.history.loadError')}</p>
            <p className="text-sm text-light-text-muted">{t('profile.history.loadErrorHint')}</p>
            <Button variant="secondary" loading={isFetching} onClick={() => { void refetch() }}>
              {t('action.retry')}
            </Button>
          </div>
        )}

        {!isLoading && !isError && (orders ?? []).length === 0 && (
          <div className="text-center py-16 space-y-3">
            <p className="text-4xl">🧾</p>
            <p className="font-semibold text-light-text">Sin pedidos aún</p>
            <p className="text-sm text-light-text-faint">Tus pedidos aparecerán aquí.</p>
          </div>
        )}

        {(orders ?? []).map((order) => (
          <div key={order.id} className="rounded-2xl bg-light-surface border border-light-divider overflow-hidden">
            {/* Collapsible header */}
            <button
              type="button"
              className="w-full text-left px-4 py-3"
              onClick={() => setExpanded(expanded === order.id ? null : order.id)}
            >
              <div className="flex items-start justify-between gap-2">
                <div className="min-w-0">
                  <div className="flex items-center gap-2 flex-wrap">
                    <span className="font-bold text-light-text text-sm">{order.orderNumber}</span>
                    <StatusPill status={order.status} />
                  </div>
                  <p className="text-xs text-light-text-muted mt-0.5">{order.restaurantName}</p>
                  <p className="text-xs text-light-text-faint">
                    {formatDate(order.createdAt, { day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' })}
                  </p>
                </div>
                <div className="flex flex-col items-end gap-1 flex-shrink-0">
                  <span className="font-bold text-ember-text">{formatCurrency(order.total)}</span>
                  <svg
                    className={`h-4 w-4 text-light-text-faint transition-transform ${expanded === order.id ? 'rotate-180' : ''}`}
                    viewBox="0 0 20 20" fill="currentColor"
                  >
                    <path fillRule="evenodd" d="M5.293 7.293a1 1 0 011.414 0L10 10.586l3.293-3.293a1 1 0 111.414 1.414l-4 4a1 1 0 01-1.414 0l-4-4a1 1 0 010-1.414z" clipRule="evenodd" />
                  </svg>
                </div>
              </div>
              {expanded !== order.id && (
                <p className="text-xs text-light-text-faint mt-1.5 truncate">
                  {order.items.map((i) => `${i.quantity}× ${i.name}`).join(', ')}
                </p>
              )}
            </button>

            {/* Expanded detail */}
            {expanded === order.id && (
              <div className="border-t border-light-divider px-4 py-3 space-y-2">
                {order.items.map((item, idx) => (
                  <div key={`${item.productId}-${idx}`} className="flex justify-between gap-3 text-sm">
                    <span className="flex min-w-0 flex-col text-light-text">
                      <span>{item.quantity}× {item.name}</span>
                      {item.modifiers.length > 0 && (
                        <span className="text-xs text-light-text-muted">{item.modifiers.join(' · ')}</span>
                      )}
                      {item.notes !== null && item.notes !== '' && (
                        <span className="text-xs italic text-light-text-muted">{item.notes}</span>
                      )}
                    </span>
                    <span className="shrink-0 text-light-text-muted tabular-nums">
                      {formatCurrency(item.unitPrice * item.quantity)}
                    </span>
                  </div>
                ))}
                {repeatBlocker(order) !== undefined && (
                  <p id={`repeat-hint-${order.id}`} className="pt-2 text-xs text-light-text-muted">
                    {repeatBlocker(order)}
                  </p>
                )}
                <div className="flex items-center gap-2 pt-2">
                  <button
                    type="button"
                    onClick={() => { void handleRepeat(order) }}
                    disabled={repeating !== null || repeatBlocker(order) !== undefined}
                    aria-describedby={repeatBlocker(order) !== undefined ? `repeat-hint-${order.id}` : undefined}
                    className="flex-1 rounded-xl bg-ember-tint text-ember-tint-on font-semibold text-sm py-2.5 hover:bg-ember-ring transition-colors disabled:opacity-50"
                  >
                    {repeating === order.id ? t('profile.history.repeating') : t('profile.history.repeat')}
                  </button>
                  <Link
                    to={`/tracking/${order.id}`}
                    className="flex-1 rounded-xl border border-light-border text-light-text-muted font-medium text-sm py-2.5 text-center hover:border-light-border-strong transition-colors"
                  >
                    Ver detalle
                  </Link>
                </div>
              </div>
            )}
          </div>
        ))}
      </main>
    </div>
  )
}
