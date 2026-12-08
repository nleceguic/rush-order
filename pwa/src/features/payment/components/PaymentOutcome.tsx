import { useEffect, useId, useState, type FormEvent, type ReactNode } from 'react'
import { useMutation } from '@tanstack/react-query'
import { CircleAlert, CircleCheck, LoaderCircle } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { RatingSheet } from '@features/tracking/components/RatingSheet'
import { claimRatingPrompt } from '@features/tracking/utils/rating'
import { Button } from '@shared/components/Button'
import { formatCurrency } from '@shared/utils/format'
import { emailReceipt, type BillPayment, type TableBill } from '../api'

interface PaymentOutcomeProps {
  payment:   BillPayment | undefined
  bill:      TableBill | undefined
  /** The status could not be read; the payment may still have gone through. */
  lost:      boolean
  onRetry:   () => void
  onRecheck: () => void
  onDone:    () => void
}

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/

/** What happened to the guest's payment, as the API, fed by Stripe's webhook, reports it. */
export function PaymentOutcome({ payment, bill, lost, onRetry, onRecheck, onDone }: PaymentOutcomeProps) {
  const { t } = useTranslation()

  if (payment === undefined || payment.status === 'Pending') {
    return (
      <Screen icon={<LoaderCircle aria-hidden="true" className="h-10 w-10 animate-spin text-light-text-muted" />}
        title={t('bill.outcome.waitingTitle')}
        body={lost ? t('bill.outcome.lost') : t('bill.outcome.waitingBody')}
      >
        {lost && <Button size={56} variant="secondary" className="w-full" onClick={onRecheck}>{t('action.retry')}</Button>}
      </Screen>
    )
  }

  if (payment.status === 'Completed') {
    const settled = bill !== undefined && bill.rounds === 0
    return (
      <>
      <Screen icon={<CircleCheck aria-hidden="true" className="h-12 w-12 text-state-ok-dot" />}
        title={t('bill.outcome.successTitle')}
        body={t('bill.outcome.successAmount', { amount: formatCurrency(payment.chargedAmount) })}
      >
        <p className="text-15 text-light-text-muted">
          {settled
            ? t('bill.outcome.settled')
            : bill !== undefined && t('bill.outcome.remaining', { amount: formatCurrency(bill.remaining + bill.reserved) })}
        </p>
        <ReceiptForm paymentId={payment.id} alreadySent={payment.receiptEmailed} />
        <Button size={56} variant="secondary" className="w-full" onClick={onDone}>{t('bill.outcome.backToTable')}</Button>
      </Screen>
      <RateAfterPaying orderId={payment.orderIds.at(-1)} />
      </>
    )
  }

  return (
    <Screen icon={<CircleAlert aria-hidden="true" className="h-12 w-12 text-state-danger-dot" />}
      title={t('bill.outcome.failedTitle')}
      body={payment.status === 'Failed' ? t('bill.outcome.failedBody') : t('bill.outcome.cancelledBody')}
    >
      <Button size={56} className="w-full" onClick={onRetry}>{t('bill.outcome.retry')}</Button>
    </Screen>
  )
}

function Screen({ icon, title, body, children }: { icon: ReactNode; title: string; body: string; children?: ReactNode }) {
  return (
    <main id="main-content" aria-live="polite" className="mx-auto flex min-h-dvh max-w-md flex-col items-center justify-center gap-5 bg-light-bg px-6 text-center text-light-text">
      {icon}
      <div className="flex flex-col gap-2">
        <h1 className="text-24 font-bold tracking-tight">{title}</h1>
        <p className="text-16 tabular-nums">{body}</p>
      </div>
      {children}
    </main>
  )
}

/** Once paid, asks how it went about the latest round, unless tracking already asked. */
function RateAfterPaying({ orderId }: { orderId: string | undefined }) {
  const [open, setOpen] = useState(false)
  useEffect(() => {
    if (orderId !== undefined && claimRatingPrompt(orderId)) setOpen(true)
  }, [orderId])
  if (orderId === undefined) return null
  return <RatingSheet orderId={orderId} open={open} onClose={() => setOpen(false)} />
}

function ReceiptForm({ paymentId, alreadySent }: { paymentId: string; alreadySent: boolean }) {
  const { t } = useTranslation()
  const inputId = useId()
  const [email, setEmail] = useState('')
  const [invalid, setInvalid] = useState(false)
  const send = useMutation({ mutationFn: (address: string) => emailReceipt(paymentId, address) })

  if (send.isSuccess) {
    return <p role="status" className="text-14 text-light-text-muted">{t('bill.outcome.receipt.sent', { email: send.variables })}</p>
  }
  if (alreadySent) return <p className="text-14 text-light-text-muted">{t('bill.outcome.receipt.already')}</p>

  const onSubmit = (e: FormEvent) => {
    e.preventDefault()
    const address = email.trim()
    if (!EMAIL.test(address)) {
      setInvalid(true)
      return
    }
    setInvalid(false)
    send.mutate(address)
  }

  return (
    <form onSubmit={onSubmit} noValidate className="flex w-full flex-col gap-1.5 text-left">
      <label htmlFor={inputId} className="text-14 font-semibold">{t('bill.outcome.receipt.label')}</label>
      <div className="flex gap-2">
        <input
          id={inputId}
          type="email"
          inputMode="email"
          autoComplete="email"
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          placeholder={t('bill.outcome.receipt.placeholder')}
          aria-invalid={invalid}
          className="h-touch min-w-0 flex-1 rounded-md border border-light-border-strong bg-light-surface px-3 text-16 text-light-text"
        />
        <Button type="submit" variant="secondary" loading={send.isPending}>{t('bill.outcome.receipt.send')}</Button>
      </div>
      {invalid && <p role="alert" className="text-13 text-state-late-fg">{t('bill.outcome.receipt.invalid')}</p>}
      {send.isError && <p role="alert" className="text-13 text-state-late-fg">{t('bill.outcome.receipt.failed')}</p>}
    </form>
  )
}
