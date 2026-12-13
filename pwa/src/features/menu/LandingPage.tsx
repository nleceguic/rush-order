import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useNavigate } from 'react-router-dom'
import { Check } from 'lucide-react'
import { useTableContext } from './TableLayout'
import { useAskStaff } from './hooks/useAskStaff'
import { useTableBill } from '@features/payment/hooks/useTableBill'
import { kitchenStatus, type KitchenStatus } from './utils/kitchenHours'
import { LanguageSwitcher } from './components/LanguageSwitcher'
import { Button } from '@shared/components/Button'
import { toast } from '@shared/components/Toast'
import type { QRData } from './types'

const STEPS = ['choose', 'send', 'track'] as const

function TableIcon() {
  return (
    <svg
      aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={2}
      strokeLinecap="round" strokeLinejoin="round" className="h-4 w-4 text-ember"
    >
      <path d="M4 10h16M7 10v9M17 10v9M8 5h8a2.5 2.5 0 0 1 0 5H8a2.5 2.5 0 0 1 0-5z" />
    </svg>
  )
}

// Re-read the clock every half minute so the screen flips when the kitchen opens or closes
// while the guest is looking at it.
function useKitchenStatus(qr: QRData | undefined): KitchenStatus | undefined {
  const [now, setNow] = useState(() => new Date())
  useEffect(() => {
    const timer = setInterval(() => setNow(new Date()), 30_000)
    return () => clearInterval(timer)
  }, [])
  return qr === undefined
    ? undefined
    : kitchenStatus(qr.kitchenOpensAt, qr.kitchenClosesAt, qr.timezone, now)
}

export default function LandingPage() {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const { qr } = useTableContext()
  const kitchen = useKitchenStatus(qr)
  const callWaiter = useAskStaff(qr?.tableId, 'CallWaiter')
  // Whoever pays a share may not have ordered from this phone, so the table's bill opens from here too.
  const bill = useTableBill(qr?.tableId)
  const billOpen = bill.data !== undefined && bill.data.rounds > 0 && !bill.data.isSettled

  // Load the menu's code while the guest reads this screen.
  useEffect(() => {
    if (qr !== undefined) void import('./QrMenuPage')
  }, [qr])

  const onCallWaiter = () => {
    callWaiter.mutate(undefined, {
      onError: () => toast.error(t('landing.callWaiterFailed')),
    })
  }

  const closed = kitchen !== undefined && !kitchen.open
  const description = qr?.description?.trim()

  return (
    <div className="mx-auto flex min-h-dvh max-w-md flex-col bg-light-bg text-light-text">
      <header className="flex flex-col gap-7 bg-light-inverse px-6 pt-6 pb-8 text-light-inverse-text">
        <div className="flex items-center justify-between gap-3">
          {qr === undefined ? (
            <span aria-hidden="true" className="h-8 w-24 animate-pulse rounded-2xl bg-light-inverse-raised" />
          ) : (
            <span className="inline-flex h-8 items-center gap-2 rounded-2xl bg-light-inverse-raised px-3 text-13 font-semibold">
              <TableIcon />
              {qr.name}
            </span>
          )}
          <LanguageSwitcher />
        </div>

        <div className="flex flex-col gap-2.5">
          <span className="text-14 text-light-inverse-text-muted">{t('landing.welcome')}</span>
          {qr === undefined ? (
            <span aria-hidden="true" className="h-9 w-56 animate-pulse rounded-md bg-light-inverse-raised" />
          ) : (
            <h1 className="text-32 leading-[1.1] font-bold tracking-tight">{qr.restaurantName}</h1>
          )}
          {description !== undefined && description !== '' && (
            <p className="text-15 text-light-inverse-text-secondary">{description}</p>
          )}
        </div>

        <p className="inline-flex min-h-5 items-center gap-2 text-13 text-light-inverse-text-secondary" aria-live="polite">
          {kitchen !== undefined && (
            <>
              <span
                aria-hidden="true"
                className={`h-2 w-2 shrink-0 rounded-pill ${kitchen.open ? 'bg-state-ok-dot' : 'bg-light-inverse-text-muted'}`}
              />
              {kitchen.open
                ? kitchen.closesAt === null
                  ? t('landing.kitchen.openAllDay')
                  : t('landing.kitchen.openUntil', { time: kitchen.closesAt })
                : t('landing.kitchen.closed', { time: kitchen.opensAt })}
            </>
          )}
        </p>
      </header>

      <main id="main-content" className="flex flex-1 flex-col gap-5 px-6 pt-7 pb-5">
        <ol className="flex flex-col gap-3.5">
          {STEPS.map((step, i) => (
            <li key={step} className="flex items-start gap-3.5">
              <span
                aria-hidden="true"
                className="flex h-8 w-8 flex-none items-center justify-center rounded-2xl bg-ember-tint text-14 font-bold text-ember-tint-on"
              >
                {i + 1}
              </span>
              <div className="flex flex-col gap-0.5">
                <span className="text-15 font-semibold">{t(`landing.steps.${step}.title`)}</span>
                <span className="text-14 leading-[1.4] text-light-text-muted">{t(`landing.steps.${step}.body`)}</span>
              </div>
            </li>
          ))}
        </ol>

        <div className="mt-auto flex flex-col gap-3">
          <Button
            size={56}
            disabled={qr === undefined || closed}
            aria-describedby={closed ? 'kitchen-closed-note' : undefined}
            onClick={() => { void navigate('order') }}
            className="w-full text-16"
          >
            {t('landing.viewMenu')}
          </Button>
          {kitchen !== undefined && !kitchen.open && (
            <p id="kitchen-closed-note" className="text-center text-13 leading-[1.4] text-light-text-muted">
              {t('landing.kitchen.closedNote', { time: kitchen.opensAt })}
            </p>
          )}
          <Button
            variant="secondary"
            size={56}
            disabled={qr === undefined || callWaiter.isSuccess}
            loading={callWaiter.isPending}
            onClick={onCallWaiter}
            className={`w-full ${callWaiter.isSuccess ? 'disabled:opacity-100' : ''}`}
          >
            {callWaiter.isSuccess && <Check aria-hidden="true" className="h-5 w-5 text-state-ok-dot" />}
            {callWaiter.isSuccess ? t('landing.waiterCalled') : t('landing.callWaiter')}
          </Button>
          {billOpen && (
            <Button variant="secondary" size={56} onClick={() => { void navigate('bill') }} className="w-full">
              {t('landing.viewBill')}
            </Button>
          )}
          <p className="text-center text-13 leading-[1.4] text-light-text-muted">{t('landing.allergyNote')}</p>
        </div>

        <p className="flex items-center justify-center gap-2 text-12 text-light-text-faint">
          <img src="/favicon.svg" alt="" width={18} height={18} className="h-[18px] w-[18px]" />
          {t('landing.poweredBy')}
        </p>
      </main>
    </div>
  )
}
