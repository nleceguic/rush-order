import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { Elements } from '@stripe/react-stripe-js'
import { useQueryClient } from '@tanstack/react-query'
import type { Appearance, StripeElementLocale } from '@stripe/stripe-js'
import { useTranslation } from 'react-i18next'
import { useLocation, useNavigate, useSearchParams } from 'react-router-dom'
import { useTableContext } from '@features/menu/TableLayout'
import { RestaurantSkeleton } from '@features/menu/components/RestaurantSkeleton'
import { useTableLiveUpdates } from '@features/tracking/hooks/useTableLiveUpdates'
import { Button } from '@shared/components/Button'
import { SegmentedControl } from '@shared/components/SegmentedControl'
import { toast } from '@shared/components/Toast'
import { colorValues } from '@shared/styles/tokens.values'
import { formatCurrency } from '@shared/utils/format'
import { billKey, type SplitMode, type StartPaymentRequest } from './api'
import { BillHeader } from './components/BillHeader'
import { DishPicker } from './components/DishPicker'
import { NothingToPay } from './components/NothingToPay'
import { PayActions } from './components/PayActions'
import { PaymentOutcome } from './components/PaymentOutcome'
import { PeoplePicker } from './components/PeoplePicker'
import { TipPicker } from './components/TipPicker'
import type { PayResult } from './hooks/usePay'
import { usePaymentOutcome } from './hooks/usePaymentOutcome'
import { useStripeLoader } from './hooks/useStripeLoader'
import { useTableBill } from './hooks/useTableBill'
import { addEuros, MIN_PEOPLE, shareFor, stillPickable, tipFor, toStripeAmount, type TipChoice } from './utils/split'

const APPEARANCE: Appearance = {
  theme: 'flat',
  variables: {
    colorPrimary:    colorValues.ember,
    colorBackground: colorValues['light-surface'],
    colorText:       colorValues['light-text'],
    fontFamily:      'Inter, system-ui, sans-serif',
    spacingUnit:     '4px',
    borderRadius:    '12px',
  },
}

const MODES: readonly SplitMode[] = ['Full', 'Equal', 'Items']

/**
 * The table's bill: the guest pays all of it, an equal share or their own dishes, plus a tip,
 * with Apple Pay, Google Pay or a card. Other guests may be paying at the same time from their
 * phones; what they take shows up here as it happens.
 */
export default function BillPage() {
  const { t, i18n } = useTranslation()
  const { qrToken, qr } = useTableContext()
  const navigate = useNavigate()
  const location = useLocation()
  const [params, setParams] = useSearchParams()
  const paymentId = params.get('payment') ?? undefined
  const ownOrderId = params.get('order')

  const tableId = qr?.tableId
  useTableLiveUpdates(tableId)
  const bill = useTableBill(tableId)
  const stripe = useStripeLoader()
  const outcome = usePaymentOutcome(paymentId)
  const queryClient = useQueryClient()

  // A payment's outcome is saved with the orders it pays, so a bill read before the outcome may
  // predate it, and BillUpdated can miss a phone that has just joined. Read it again, and until
  // then say nothing about what is left. The mark is when the outcome first arrived: BillUpdated
  // reads the payment again too, and a later answer must not hide a bill that is already fresh.
  const outcomeKnown = outcome.data !== undefined && outcome.data.status !== 'Pending'
  const [knownAt, setKnownAt] = useState<{ paymentId: string; at: number } | null>(null)
  if (outcomeKnown && paymentId !== undefined && knownAt?.paymentId !== paymentId) {
    setKnownAt({ paymentId, at: outcome.dataUpdatedAt })
  }
  const knownSince = knownAt !== null && knownAt.paymentId === paymentId ? knownAt.at : null
  useEffect(() => {
    if (knownSince !== null) void queryClient.invalidateQueries({ queryKey: billKey(tableId) })
  }, [knownSince, queryClient, tableId])
  const billAfterOutcome = knownSince !== null && bill.dataUpdatedAt > knownSince ? bill.data : undefined

  const [mode, setMode] = useState<SplitMode>('Full')
  const [people, setPeople] = useState(MIN_PEOPLE)
  const [picked, setPicked] = useState<Set<string>>(new Set())
  const [tip, setTip] = useState<TipChoice>({ kind: 'none' })
  // What the guest is paying stays put until Stripe answers. Their own reservation reaches the
  // bill first, and on the last share it leaves nothing to pay, which would take the card form,
  // and the payment with it, off the page.
  const [payingAmount, setPayingAmount] = useState<number | null>(null)
  // Kept here: once closed, the bill reads back with no rounds and the closing screen is gone.
  const [closedEmpty, setClosedEmpty] = useState(false)

  // Once someone at the table splits equally or by dish, open the screen the same way.
  const lockedMode = bill.data?.splitMode ?? null
  const lockedParts = bill.data?.splitParts ?? null
  useEffect(() => {
    if (lockedMode === 'Equal' || lockedMode === 'Items') setMode(lockedMode)
    if (lockedParts !== null) setPeople(lockedParts)
  }, [lockedMode, lockedParts])

  const lines = bill.data?.lines
  // Paying straight from the cart picks that order's dishes once, unless the table already splits equally.
  const ownOrderPicked = useRef(false)
  useEffect(() => {
    if (ownOrderId === null || ownOrderPicked.current || lines === undefined) return
    ownOrderPicked.current = true
    if (lockedMode === 'Equal') return
    const own = lines.filter((l) => l.orderId === ownOrderId && l.state === 'Unpaid').map((l) => l.orderItemId)
    if (own.length === 0) return
    setMode('Items')
    setPicked(new Set(own))
  }, [ownOrderId, lines, lockedMode])

  // Dishes another guest has just taken drop out of this guest's selection.
  useEffect(() => {
    if (lines !== undefined) setPicked((p) => stillPickable(lines, p))
  }, [lines])

  const menuPath = `/menu/${qrToken}/order`
  const goBack = () => {
    // Opened from a link inside the app: go back there; opened directly: the menu.
    if (location.key !== 'default') void navigate(-1)
    else void navigate(menuPath)
  }

  const share = useMemo(
    () => (bill.data === undefined ? null : shareFor(bill.data, mode, people, picked)),
    [bill.data, mode, people, picked],
  )

  if (paymentId !== undefined) {
    return (
      <PaymentOutcome
        payment={outcome.data}
        bill={billAfterOutcome}
        lost={outcome.isError}
        onRecheck={() => { void outcome.refetch() }}
        onRetry={() => setParams({}, { replace: true })}
        onDone={() => { void navigate(menuPath) }}
      />
    )
  }

  if (closedEmpty) {
    return (
      <CenteredMessage title={t('bill.nothingToPay.closedTitle')} body={t('bill.nothingToPay.closedBody')}>
        <Button size={56} className="w-full" onClick={() => { void navigate(menuPath) }}>{t('bill.outcome.backToTable')}</Button>
      </CenteredMessage>
    )
  }

  if (qr === undefined || (bill.isPending && bill.fetchStatus !== 'idle')) return <RestaurantSkeleton />

  if (bill.data === undefined) {
    return (
      <CenteredMessage title={t('bill.error.title')} body={t('bill.error.body')}>
        <Button size={56} className="w-full" loading={bill.isRefetching} onClick={() => { void bill.refetch() }}>
          {t('action.retry')}
        </Button>
      </CenteredMessage>
    )
  }

  const data = bill.data
  if (data.rounds === 0 || share === null) {
    return (
      <CenteredMessage title={t('bill.empty.title')} body={t('bill.empty.body')}>
        <Button size={56} className="w-full" onClick={() => { void navigate(menuPath) }}>{t('bill.empty.action')}</Button>
      </CenteredMessage>
    )
  }

  // No card payment can settle a bill of nothing; the guest closes it instead.
  if (data.total === 0) {
    return (
      <NothingToPay
        tableId={data.tableId}
        tableName={data.tableName}
        rounds={data.rounds}
        onBack={goBack}
        onClosed={() => setClosedEmpty(true)}
      />
    )
  }

  const tipAmount = share.blocked === null ? tipFor(share.amount, tip) : 0
  const charged = addEuros(share.amount, tipAmount)
  const footerAmount = payingAmount ?? charged
  const tipValid = tip.kind !== 'custom' || Number.isFinite(tip.amount)
  const request: Omit<StartPaymentRequest, 'method'> | null = share.blocked === null && share.amount > 0 && tipValid
    ? {
        mode,
        expectedAmount: share.amount,
        tipAmount,
        ...(mode === 'Equal' ? { splitParts: people } : {}),
        ...(mode === 'Items' ? { orderItemIds: [...picked] } : {}),
      }
    : null

  const shareLabel = mode === 'Equal'
    ? t('bill.breakdown.equal', { n: Math.min(data.equalSharesTaken + 1, people), count: people })
    : mode === 'Items'
      ? t('bill.breakdown.items')
      : data.paid > 0 ? t('bill.breakdown.rest') : t('bill.breakdown.full')

  const onResult = (result: PayResult) => {
    if (result.kind === 'started') {
      setParams({ payment: result.payment.paymentId }, { replace: false })
    } else if (result.kind === 'refused') {
      // Codes look like bill.items_unavailable; the copy lives under bill.refused.items_unavailable.
      const reason = result.code?.replace(/^bill\./, '') ?? 'generic'
      toast.error(t([`bill.refused.${reason}`, 'bill.refused.generic']))
    }
  }

  const returnUrl = (id: string) => `${window.location.origin}/menu/${qrToken}/bill?payment=${id}`
  const toggle = (id: string) => setPicked((p) => {
    const next = new Set(p)
    if (next.has(id)) next.delete(id)
    else next.add(id)
    return next
  })

  return (
    <div className="mx-auto flex min-h-dvh max-w-md flex-col bg-light-bg text-light-text">
      <main id="main-content" className="flex-1 pb-6">
        <BillHeader tableName={data.tableName} rounds={data.rounds} total={data.total} onBack={goBack} />

        <div className="flex flex-col gap-5 px-4">
          <SegmentedControl
            aria-label={t('bill.modes.label')}
            options={MODES.map((m) => ({ value: m, label: t(`bill.modes.${m}`) }))}
            value={mode}
            onValueChange={setMode}
          />

          {data.paid > 0 && (
            <p className="text-14 tabular-nums text-light-text-muted">
              {t('bill.alreadyPaid', { paid: formatCurrency(data.paid), remaining: formatCurrency(data.remaining + data.reserved) })}
            </p>
          )}

          {mode === 'Equal' && (
            <PeoplePicker people={people} onChange={setPeople} locked={lockedParts !== null} />
          )}
          {mode === 'Items' && <DishPicker lines={data.lines} picked={picked} onToggle={toggle} />}

          <TipPicker choice={tip} onChange={setTip} />

          {/* Read out whole whenever the people, the dishes or the tip change what the guest pays. */}
          <dl aria-live="polite" aria-atomic="true" className="flex flex-col gap-2 text-14">
            <div className="flex justify-between text-light-text-muted">
              <dt>{shareLabel}</dt>
              <dd className="tabular-nums">{formatCurrency(share.amount)}</dd>
            </div>
            <div className="flex justify-between text-light-text-muted">
              <dt>{t('bill.breakdown.tip')}</dt>
              <dd className="tabular-nums">{formatCurrency(tipAmount)}</dd>
            </div>
            <div className="flex justify-between border-t border-light-border pt-2.5 text-17 font-bold">
              <dt>{t('bill.breakdown.total')}</dt>
              <dd className="tabular-nums">{formatCurrency(charged)}</dd>
            </div>
          </dl>

          {share.blocked !== null && (
            <p role="status" className="rounded-lg bg-ember-tint px-3 py-2.5 text-14 text-ember-tint-on">
              {t(`bill.blocked.${share.blocked}`, { count: lockedParts ?? people, mode: t(`bill.modes.${lockedMode ?? 'Full'}`) })}
            </p>
          )}
        </div>
      </main>

      <footer className="sticky bottom-0 border-t border-light-border bg-light-bg px-4 pb-[max(1.375rem,env(safe-area-inset-bottom))] pt-3.5">
        {stripe.data !== undefined && footerAmount > 0 ? (
          <Elements
            stripe={stripe.data}
            options={{
              mode:       'payment',
              amount:     toStripeAmount(footerAmount),
              currency:   data.currency.toLowerCase(),
              appearance: APPEARANCE,
              locale:     (i18n.resolvedLanguage ?? 'es') as StripeElementLocale,
            }}
          >
            <PayActions
              tableId={data.tableId}
              request={request}
              charged={footerAmount}
              returnUrl={returnUrl}
              onResult={onResult}
              onPaying={(paying) => setPayingAmount(paying ? charged : null)}
            />
          </Elements>
        ) : stripe.isError ? (
          <div className="flex flex-col gap-2">
            <p role="alert" className="text-14 text-light-danger">{t('bill.pay.unavailable')}</p>
            <Button variant="secondary" className="w-full" loading={stripe.isRefetching} onClick={() => { void stripe.refetch() }}>
              {t('action.retry')}
            </Button>
          </div>
        ) : (
          <Button size={56} className="w-full" disabled loading={stripe.isPending}>{t('bill.pay.card')}</Button>
        )}
      </footer>
    </div>
  )
}

function CenteredMessage({ title, body, children }: { title: string; body: string; children: ReactNode }) {
  return (
    <main id="main-content" className="mx-auto flex min-h-dvh max-w-md flex-col items-center justify-center gap-6 bg-light-bg px-6 text-center text-light-text">
      <div className="flex flex-col gap-2">
        <h1 className="text-24 font-bold tracking-tight">{title}</h1>
        <p className="text-15 leading-body text-light-text-muted">{body}</p>
      </div>
      {children}
    </main>
  )
}
