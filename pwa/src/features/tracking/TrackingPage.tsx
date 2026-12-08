import { useEffect, useRef, useState } from 'react'
import { isAxiosError } from 'axios'
import { useTranslation } from 'react-i18next'
import { Link, useParams } from 'react-router-dom'
import { useTableContext } from '@features/menu/TableLayout'
import { Button } from '@shared/components/Button'
import { Spinner } from '@shared/components/Spinner'
import { useOrderTracking } from './hooks/useOrderTracking'
import { useTableLiveUpdates } from './hooks/useTableLiveUpdates'
import { TrackingHeader } from './components/TrackingHeader'
import { StatusSteps } from './components/StatusSteps'
import { PushToggle } from './components/PushToggle'
import { OrderSummary } from './components/OrderSummary'
import { TrackingActions } from './components/TrackingActions'
import { RatingSheet } from './components/RatingSheet'
import { currentStep, minutesLeft, stepTimes } from './utils/status'

const RATED_PREFIX = 'rush-order-rating-asked:'

/** Re-renders every 30 s so "about 12 minutes" counts down between server updates. */
function useNow(intervalMs = 30_000): number {
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), intervalMs)
    return () => clearInterval(timer)
  }, [intervalMs])
  return now
}

/** The guest follows one order live, from the kitchen to the table. */
export default function TrackingPage() {
  const { t } = useTranslation()
  const { qrToken } = useTableContext()
  const { orderId = '' } = useParams<{ orderId: string }>()
  const tracking = useOrderTracking(orderId)
  const live = useTableLiveUpdates(tracking.data?.tableId)
  const now = useNow()

  const data = tracking.data
  const step = data === undefined ? null : currentStep(data.status, data.history)

  // Ask for a rating once the food is on the table, never before, and only once per order.
  const ratingKey = RATED_PREFIX + orderId
  const [ratingOpen, setRatingOpen] = useState(false)
  useEffect(() => {
    if (step !== 'served' || sessionStorage.getItem(ratingKey) !== null) return
    sessionStorage.setItem(ratingKey, '1')
    setRatingOpen(true)
  }, [step, ratingKey])

  // A short buzz when the order turns ready while the guest is looking, not on opening a ready order.
  const previousStep = useRef(step)
  useEffect(() => {
    if (previousStep.current !== null && previousStep.current !== 'ready' && step === 'ready' && 'vibrate' in navigator) {
      navigator.vibrate([200, 100, 200])
    }
    previousStep.current = step
  }, [step])

  if (tracking.isPending) {
    return (
      <div className="flex min-h-dvh items-center justify-center bg-light-bg">
        <Spinner size="lg" />
      </div>
    )
  }

  if (data === undefined) {
    const notFound = isAxiosError(tracking.error) && tracking.error.response?.status === 404
    return (
      <main id="main-content" className="mx-auto flex min-h-dvh max-w-md flex-col items-center justify-center gap-4 bg-light-bg px-6 text-center">
        <p role="alert" className="text-16 font-semibold text-light-text">
          {notFound ? t('tracking.error.notFound') : t('tracking.error.title')}
        </p>
        {notFound ? (
          <Link to={`/menu/${qrToken}/order`} className="text-15 font-semibold text-ember-text underline">
            {t('tracking.error.backToMenu')}
          </Link>
        ) : (
          <Button variant="secondary" loading={tracking.isFetching} onClick={() => { void tracking.refetch() }}>
            {t('tracking.error.retry')}
          </Button>
        )}
      </main>
    )
  }

  const kitchenDone = step === 'ready' || step === 'served' || step === null

  return (
    <div className="mx-auto flex min-h-dvh max-w-md flex-col bg-light-bg text-light-text">
      <TrackingHeader
        orderNumber={data.orderNumber}
        tableName={data.tableName}
        sentAt={data.createdAt}
        step={step}
        minutes={minutesLeft(data.estimatedReadyAt, now)}
        live={live}
      />

      <main id="main-content" className="flex flex-1 flex-col gap-4 px-4 pt-5 pb-5">
        <StatusSteps step={step} times={stepTimes(data)} />
        {!kitchenDone && <PushToggle orderId={data.id} />}
        <OrderSummary tableId={data.tableId} />
        <TrackingActions qrToken={qrToken} tableId={data.tableId} orderId={data.id} />
      </main>

      <RatingSheet orderId={data.id} open={ratingOpen} onClose={() => setRatingOpen(false)} />
    </div>
  )
}
