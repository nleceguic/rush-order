import { Check } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Link, useNavigate } from 'react-router-dom'
import { Button } from '@shared/components/Button'
import { focusVisible } from '@shared/components/focus'
import { toast } from '@shared/components/Toast'
import { useCallWaiter } from '@features/menu/hooks/useCallWaiter'
import { useTableServiceRequests } from '@features/menu/hooks/useServiceRequests'

interface TrackingActionsProps {
  qrToken: string
  tableId: string
  orderId: string
}

/** Another round, the waiter and the bill: what the guest can do while waiting. */
export function TrackingActions({ qrToken, tableId, orderId }: TrackingActionsProps) {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const callWaiter = useCallWaiter(tableId)
  const requests = useTableServiceRequests(tableId)

  // The waiter's state comes from the server, so a reload or another guest's call shows too.
  const waiter = requests.data?.find((r) => r.type === 'CallWaiter')
  const waiterLabel = waiter === undefined
    ? t('tracking.actions.callWaiter')
    : waiter.status === 'Acknowledged'
      ? t('tracking.actions.waiterComing')
      : t('tracking.actions.waiterCalled')

  const onCallWaiter = () => {
    callWaiter.mutate(undefined, {
      onError: () => toast.error(t('landing.callWaiterFailed')),
    })
  }

  return (
    <div className="mt-auto flex flex-col gap-2.5">
      <div className="grid grid-cols-2 gap-2.5">
        <Link
          to={`/menu/${qrToken}/order`}
          className={[
            'flex min-h-touch-large items-center justify-center rounded-xl border border-light-border-strong',
            'bg-light-surface px-3 text-center text-15 font-semibold text-light-text hover:bg-light-bg',
            focusVisible,
          ].join(' ')}
        >
          {t('tracking.actions.anotherRound')}
        </Link>
        <Button
          variant="secondary"
          size={56}
          disabled={waiter !== undefined}
          loading={callWaiter.isPending}
          onClick={onCallWaiter}
          aria-live="polite"
          className={`px-2 leading-tight ${waiter !== undefined ? 'disabled:opacity-100' : ''}`}
        >
          {waiter !== undefined && <Check aria-hidden="true" className="h-5 w-5 flex-none text-state-ok-dot" />}
          {waiterLabel}
        </Button>
      </div>
      <Button size={56} onClick={() => { void navigate(`/payment/${orderId}`) }} className="w-full">
        {t('tracking.actions.bill')}
      </Button>
    </div>
  )
}
