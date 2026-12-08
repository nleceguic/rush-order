import { useTranslation } from 'react-i18next'
import { StatusDot, type Status } from '@shared/components/StatusDot'
import { STEPS, shortOrderNumber, type Step } from '../utils/status'
import { formatTime } from '../utils/time'
import type { LiveState } from '../hooks/useTableLiveUpdates'

const DOT: Record<Step, Status> = {
  received: 'new',
  kitchen:  'cooking',
  ready:    'ready',
  served:   'served',
}

interface TrackingHeaderProps {
  orderNumber: string
  tableName:   string | null
  sentAt:      string
  /** Null once the order was cancelled. */
  step:        Step | null
  minutes:     number | null
  live:        LiveState
}

/** The dark block on top: which order, where it is now and, when the kitchen knows, how long. */
export function TrackingHeader({ orderNumber, tableName, sentAt, step, minutes, live }: TrackingHeaderProps) {
  const { t } = useTranslation()
  const number = shortOrderNumber(orderNumber)
  const reached = step === null ? 0 : STEPS.indexOf(step) + 1

  // Minutes only make sense before the food leaves the kitchen, and only when the API gave them.
  const showEta = minutes !== null && (step === 'received' || step === 'kitchen')
  const key = step ?? 'cancelled'
  const headline = showEta ? t('tracking.headline.eta', { count: minutes }) : t(`tracking.headline.${key}`)

  return (
    <header className="flex flex-col gap-[18px] bg-light-inverse px-6 pt-6 pb-7 text-light-inverse-text">
      <div className="flex items-center justify-between gap-3 text-13 text-light-inverse-text-muted tabular-nums">
        <span>
          {tableName === null
            ? t('tracking.order', { number })
            : t('tracking.orderAtTable', { number, table: tableName })}
        </span>
        <span>{t('tracking.sentAt', { time: formatTime(sentAt) })}</span>
      </div>

      <div className="flex flex-col gap-1.5" aria-live="polite" aria-atomic="true">
        {step === null
          ? <StatusDot status="late" label={t('tracking.status.cancelled')} variant="plain" />
          : <StatusDot status={DOT[step]} label={t(`tracking.status.${step}`)} variant="plain" />}
        <h1 className="text-28 leading-[1.15] font-bold tracking-tight">{headline}</h1>
        <p className="text-14 text-light-inverse-text-secondary">{t(`tracking.sub.${key}`)}</p>
      </div>

      <div
        role="img"
        aria-label={t('tracking.progress', { current: reached, total: STEPS.length })}
        className="grid grid-cols-4 gap-1.5"
      >
        {STEPS.map((s, i) => (
          <span
            key={s}
            className={`h-1.5 rounded-pill transition-colors duration-500 motion-reduce:transition-none ${i < reached ? 'bg-ember' : 'bg-dark-border-strong'}`}
          />
        ))}
      </div>

      {live === 'reconnecting' && (
        <p role="status" className="text-13 text-light-inverse-text-muted">{t('tracking.reconnecting')}</p>
      )}
    </header>
  )
}
