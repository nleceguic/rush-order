import { useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { useElements, useStripe } from '@stripe/react-stripe-js'
import { billKey, cancelPayment, refusalCode, startPayment, type StartPaymentRequest, type StartedPayment, type WalletMethod } from '../api'

export type PayResult =
  | { kind: 'started'; payment: StartedPayment }
  /** The server would not take the part (someone else took it, the amount moved…). */
  | { kind: 'refused'; code: string | null }
  /** Stripe stopped before charging: a field left empty, a closed wallet sheet. */
  | { kind: 'stopped'; message: string | undefined }

/**
 * Starts a payment for the guest's part and confirms it with Stripe on the phone. Whatever Stripe
 * says here, the payment is done only when the API reports it Completed, which happens once
 * Stripe's webhook arrives; a declined card is likewise reported Failed by the webhook.
 */
export function usePay(tableId: string, returnUrl: (paymentId: string) => string) {
  const stripe = useStripe()
  const elements = useElements()
  const queryClient = useQueryClient()
  const [paying, setPaying] = useState(false)

  const pay = async (request: Omit<StartPaymentRequest, 'method'>, method: WalletMethod): Promise<PayResult> => {
    if (stripe === null || elements === null) return { kind: 'stopped', message: undefined }
    setPaying(true)
    try {
      // Stripe checks the form before anything is reserved for the guest.
      const { error: formError } = await elements.submit()
      if (formError !== undefined) return { kind: 'stopped', message: formError.message }

      let payment: StartedPayment
      try {
        payment = await startPayment(tableId, { ...request, method })
      } catch (error) {
        void queryClient.invalidateQueries({ queryKey: billKey(tableId) })
        return { kind: 'refused', code: refusalCode(error) }
      }

      const { error } = await stripe.confirmPayment({
        elements,
        clientSecret: payment.clientSecret,
        confirmParams: { return_url: returnUrl(payment.paymentId) },
        redirect: 'if_required',
      })

      // A card error reached the bank: the webhook records the decline, so wait for it like a
      // success. Anything else stopped before a charge, so give the part back to the table.
      if (error !== undefined && error.type !== 'card_error') {
        void cancelPayment(payment.paymentId).catch(() => undefined)
        return { kind: 'stopped', message: error.message }
      }
      return { kind: 'started', payment }
    } finally {
      setPaying(false)
    }
  }

  return { pay, paying, ready: stripe !== null && elements !== null }
}
