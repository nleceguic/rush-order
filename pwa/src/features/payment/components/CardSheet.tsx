import { useState } from 'react'
import { PaymentElement } from '@stripe/react-stripe-js'
import { Lock } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Button } from '@shared/components/Button'
import { Sheet } from '@shared/components/Sheet'
import { formatCurrency } from '@shared/utils/format'

interface CardSheetProps {
  open:         boolean
  onOpenChange: (open: boolean) => void
  amount:       number
  paying:       boolean
  error:        string | null
  onPay:        () => void
}

/** Stripe's own card form in a sheet: the card number never touches our code. */
export function CardSheet({ open, onOpenChange, amount, paying, error, onPay }: CardSheetProps) {
  const { t } = useTranslation()
  const [complete, setComplete] = useState(false)

  return (
    <Sheet
      open={open}
      // Closing the sheet mid-confirmation would hide the 3-D Secure step from the guest.
      onOpenChange={(next) => { if (!paying) onOpenChange(next) }}
      title={t('bill.pay.cardTitle')}
      footer={
        <div className="flex flex-col gap-2">
          {error !== null && <p role="alert" className="text-14 text-state-late-fg">{error}</p>}
          <Button size={56} className="w-full tabular-nums" loading={paying} disabled={!complete} onClick={onPay}>
            {t('bill.pay.submit', { amount: formatCurrency(amount) })}
          </Button>
          <p className="flex items-center justify-center gap-1.5 text-12 text-light-text-muted">
            <Lock aria-hidden="true" className="h-3.5 w-3.5" />
            {t('bill.pay.secure')}
          </p>
        </div>
      }
    >
      <PaymentElement
        options={{ layout: 'tabs', wallets: { applePay: 'never', googlePay: 'never' } }}
        onChange={(e) => setComplete(e.complete)}
      />
    </Sheet>
  )
}
