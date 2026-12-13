import { useState } from 'react'
import { ExpressCheckoutElement } from '@stripe/react-stripe-js'
import type { StripeExpressCheckoutElementConfirmEvent } from '@stripe/stripe-js'
import { useTranslation } from 'react-i18next'
import { Button } from '@shared/components/Button'
import type { StartPaymentRequest } from '../api'
import { usePay, type PayResult } from '../hooks/usePay'
import { CardSheet } from './CardSheet'

interface PayActionsProps {
  tableId:   string
  request:   Omit<StartPaymentRequest, 'method'> | null
  charged:   number
  returnUrl: (paymentId: string) => string
  onResult:  (result: PayResult) => void
  /** True from the moment the guest pays until Stripe has answered. */
  onPaying:  (paying: boolean) => void
}

/**
 * Apple Pay or Google Pay, whichever the phone offers (Stripe decides and hides it otherwise),
 * and the card form in a sheet. Both pay the same part through the same Stripe Elements.
 */
export function PayActions({ tableId, request, charged, returnUrl, onResult, onPaying }: PayActionsProps) {
  const { t } = useTranslation()
  const { pay, paying, ready } = usePay(tableId, returnUrl)
  const [walletShown, setWalletShown] = useState(false)
  const [sheetOpen, setSheetOpen] = useState(false)
  const [cardError, setCardError] = useState<string | null>(null)
  const disabled = request === null || !ready

  const onWalletConfirm = async (event: StripeExpressCheckoutElementConfirmEvent) => {
    if (request === null) {
      event.paymentFailed({ reason: 'fail' })
      return
    }
    const method = event.expressPaymentType === 'apple_pay' ? 'ApplePay' : 'GooglePay'
    onPaying(true)
    try {
      const result = await pay(request, method)
      if (result.kind !== 'started') event.paymentFailed({ reason: 'fail' })
      onResult(result)
    } finally {
      onPaying(false)
    }
  }

  const onCardPay = async () => {
    if (request === null) return
    setCardError(null)
    onPaying(true)
    try {
      const result = await pay(request, 'Card')
      if (result.kind === 'stopped') {
        setCardError(result.message ?? t('bill.refused.generic'))
        return
      }
      setSheetOpen(false)
      onResult(result)
    } finally {
      onPaying(false)
    }
  }

  return (
    <div className="flex flex-col gap-2.5">
      <div className={walletShown && !disabled ? '' : 'hidden'}>
        <ExpressCheckoutElement
          options={{
            buttonHeight: 55,
            buttonType: { applePay: 'plain', googlePay: 'pay' },
            paymentMethods: { applePay: 'always', googlePay: 'always', link: 'never', amazonPay: 'never', paypal: 'never' },
          }}
          onReady={({ availablePaymentMethods }) => setWalletShown(availablePaymentMethods !== undefined)}
          onConfirm={(event) => { void onWalletConfirm(event) }}
        />
      </div>
      <Button
        size={56}
        className="w-full"
        disabled={disabled}
        onClick={() => { setCardError(null); setSheetOpen(true) }}
      >
        {t('bill.pay.card')}
      </Button>
      <CardSheet
        open={sheetOpen}
        onOpenChange={setSheetOpen}
        amount={charged}
        paying={paying}
        error={cardError}
        onPay={() => { void onCardPay() }}
      />
    </div>
  )
}
