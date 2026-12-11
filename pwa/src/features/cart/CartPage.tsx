import { useMemo, useRef, useState } from 'react'
import { ChevronLeft } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Link, useLocation, useNavigate } from 'react-router-dom'
import { useTableContext } from '@features/menu/TableLayout'
import { useMenu } from '@features/menu/hooks/useMenu'
import { useMenuAvailability } from '@features/menu/hooks/useMenuAvailability'
import { RestaurantSkeleton } from '@features/menu/components/RestaurantSkeleton'
import { useRecommendations } from '@features/recommendations/hooks/useRecommendations'
import { Button } from '@shared/components/Button'
import { RadioCard, RadioCardGroup } from '@shared/components/RadioCard'
import { focusVisible } from '@shared/components/focus'
import { toast } from '@shared/components/Toast'
import { useAuthStore } from '@shared/store/authStore'
import { useCartStore } from '@shared/store/cartStore'
import { formatCurrency } from '@shared/utils/format'
import type { CartItem } from '@shared/types'
import type { MenuProduct } from '@features/menu/types'
import { CartLine } from './components/CartLine'
import { CartSuggestions } from './components/CartSuggestions'
import { PointsRedemption } from './components/PointsRedemption'
import { PriceSummary } from './components/PriceSummary'
import { useSubmitOrder } from './hooks/useSubmitOrder'
import { useTableOrders } from './hooks/useTableOrders'
import {
  cartTotals, isAnotherRound, maxRedeemablePoints, pickSuggestions, pointsToEuros, type PayTiming,
} from './utils/order'

// The order note travels with the order; the server keeps up to 500 characters.
const MAX_NOTE_LENGTH = 500

export interface CartRouteState { fromMenu?: boolean }

/** The guest's order before it goes to the kitchen: the first one at the table, or another round. */
export default function CartPage() {
  const { t, i18n } = useTranslation()
  const { qrToken, qr } = useTableContext()
  const navigate = useNavigate()
  const location = useLocation()
  const menuPath = `/menu/${qrToken}/order`

  const liveItems       = useCartStore((s) => s.items)
  const liveNotes       = useCartStore((s) => s.notes)
  const roundsSent      = useCartStore((s) => s.completedOrders.length)
  const setNotes        = useCartStore((s) => s.setNotes)
  const addItem         = useCartStore((s) => s.addItem)
  const updateQuantity  = useCartStore((s) => s.updateQuantity)
  const removeItem      = useCartStore((s) => s.removeItem)
  const restoreItem     = useCartStore((s) => s.restoreItem)
  const loyaltyBalance  = useAuthStore((s) => s.user?.loyaltyPoints ?? 0)

  const [payChoice, setPayChoice]   = useState<PayTiming>('later')
  const [pointsChoice, setPoints]   = useState(0)
  const { submit, submitting, error, sent } = useSubmitOrder()
  const shown = useRef({ items: liveItems, notes: liveNotes })
  if (!sent.current) shown.current = { items: liveItems, notes: liveNotes }
  const { items, notes } = shown.current

  const menu = useMenu(qr !== undefined ? qrToken : undefined, i18n.resolvedLanguage ?? 'es')
  useMenuAvailability(qrToken, menu.data !== undefined)
  const products = useMemo(
    () => new Map<string, MenuProduct>((menu.data?.categories ?? []).flatMap((c) => c.products.map((p) => [p.id, p]))),
    [menu.data],
  )

  const tableOrders = useTableOrders(qr?.tableId)
  const recommendations = useRecommendations(
    qr !== undefined && qr.upsellingEnabled !== false ? qr.restaurantId : undefined,
    items.map((i) => i.productId),
  )

  if (qr === undefined) return <RestaurantSkeleton />

  const vatRate      = qr.vatRate ?? 0
  const onlinePay    = qr.onlinePaymentEnabled === true
  const payTiming    = onlinePay ? payChoice : 'later'
  const subtotal     = cartTotals(items, vatRate).subtotal
  // The cart may have shrunk since the points were chosen; never send more than it allows.
  const points       = Math.min(pointsChoice, maxRedeemablePoints(loyaltyBalance, subtotal))
  const totals       = cartTotals(items, vatRate, pointsToEuros(points))
  const anotherRound = isAnotherRound(tableOrders.data, roundsSent)
  const soldOut      = items.filter((i) => products.get(i.productId)?.isAvailable === false)
  const suggestions  = pickSuggestions(recommendations.data ?? [], items, products)

  const goBack = () => {
    if ((location.state as CartRouteState | null)?.fromMenu === true) void navigate(-1)
    else void navigate(menuPath, { replace: true })
  }

  const removeLine = (item: CartItem) => {
    const index = items.findIndex((i) => i.key === item.key)
    removeItem(item.key)
    toast.withAction(t('cart.removed', { name: item.name }), {
      label:   t('cart.undo'),
      onClick: () => restoreItem(item, index),
    })
  }

  const total = formatCurrency(totals.total)

  return (
    // The fixed footer grows with the error above the button; leave room so the total stays in view.
    <div className={`mx-auto min-h-dvh max-w-md bg-light-bg text-light-text ${error !== null ? 'pb-[230px]' : 'pb-[120px]'}`}>
      <header className="flex items-center gap-3 p-4">
        <button
          type="button"
          onClick={goBack}
          aria-label={t('cart.back')}
          className={`inline-flex h-touch w-touch shrink-0 items-center justify-center rounded-pill border border-light-border bg-light-surface text-light-text hover:bg-light-bg ${focusVisible}`}
        >
          <ChevronLeft aria-hidden="true" className="h-5 w-5" />
        </button>
        <div className="flex min-w-0 flex-col">
          <h1 className="text-20 font-bold">{anotherRound ? t('cart.newRoundTitle') : t('cart.title')}</h1>
          <span className="text-13 text-light-text-muted">
            {anotherRound ? t('cart.subtitleNewRound', { table: qr.name }) : t('cart.subtitle', { table: qr.name })}
          </span>
        </div>
      </header>

      <main id="main-content">
        {items.length === 0 ? (
          <div className="flex flex-col items-center gap-3 px-6 py-16 text-center">
            <p className="text-16 font-semibold">{t('cart.empty')}</p>
            <p className="text-14 text-light-text-muted">{t('cart.emptyHint')}</p>
            <Link
              to={menuPath}
              replace
              className={`mt-2 inline-flex min-h-touch items-center rounded-md border border-light-border-strong bg-light-surface px-5 text-14 font-semibold ${focusVisible}`}
            >
              {t('cart.backToMenu')}
            </Link>
          </div>
        ) : (
          <>
            {soldOut.length > 0 && (
              <p role="alert" className="mx-4 mb-3 rounded-xl bg-light-inverse px-4 py-3 text-14 text-light-inverse-text">
                {t('cart.soldOutWarning', { count: soldOut.length, names: soldOut.map((i) => i.name).join(', ') })}
              </p>
            )}

            <section aria-label={t('cart.lines')} className="mx-4 rounded-2xl border border-light-border bg-light-surface px-4 py-1">
              <ul>
                {items.map((item) => (
                  <CartLine
                    key={item.key}
                    item={item}
                    unavailable={soldOut.includes(item)}
                    onQuantity={(q) => updateQuantity(item.key, q)}
                    onRemove={() => removeLine(item)}
                  />
                ))}
              </ul>
              <label className="flex flex-col gap-1.5 py-3.5">
                <span className="text-13 font-semibold text-light-text-muted">{t('cart.notes')}</span>
                <input
                  value={notes}
                  onChange={(e) => setNotes(e.target.value)}
                  maxLength={MAX_NOTE_LENGTH}
                  placeholder={t('cart.notesPlaceholder')}
                  className={`h-12 rounded-lg border border-light-border-strong bg-light-surface px-3.5 text-16 text-light-text placeholder:text-light-text-faint ${focusVisible}`}
                />
              </label>
            </section>

            <CartSuggestions
              suggestions={suggestions}
              onAdd={(s) => addItem({ productId: s.productId, name: s.name, price: s.price })}
            />

            <section aria-labelledby="pay-when" className="flex flex-col gap-2.5 px-4 pt-5">
              <h2 id="pay-when" className="text-15 font-bold">{t('cart.payWhen')}</h2>
              <RadioCardGroup
                aria-labelledby="pay-when"
                value={payTiming}
                onValueChange={(v) => setPayChoice(v === 'now' ? 'now' : 'later')}
              >
                <RadioCard value="later" label={t('cart.payLater')} description={t('cart.payLaterHint')} />
                {onlinePay && <RadioCard value="now" label={t('cart.payNow')} description={t('cart.payNowHint')} />}
              </RadioCardGroup>
            </section>

            <div className="mx-4 mt-5">
              <PriceSummary subtotal={totals.subtotal} vatRate={vatRate} discount={totals.discount}>
                <PointsRedemption cartTotal={totals.subtotal} redeemedPoints={points} onChange={setPoints} />
              </PriceSummary>
            </div>
          </>
        )}
      </main>

      {items.length > 0 && (
        <footer className="fixed inset-x-0 bottom-0 z-30 mx-auto flex max-w-md flex-col gap-2.5 border-t border-light-border bg-light-bg px-4 pt-3.5 pb-[max(22px,env(safe-area-inset-bottom))]">
          {error !== null && (
            <p role="alert" className="rounded-xl bg-light-inverse px-4 py-3 text-14 text-light-inverse-text">
              {error}
            </p>
          )}
          <Button
            size={56}
            className="w-full tabular-nums"
            loading={submitting}
            disabled={soldOut.length > 0}
            onClick={() => { void submit({ tableId: qr.tableId, vatRate, payTiming, redeemedPoints: points }) }}
          >
            {payTiming === 'now' ? t('cart.payAndSend', { total }) : t('cart.sendToKitchen', { total })}
          </Button>
        </footer>
      )}
    </div>
  )
}
