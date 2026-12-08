import { useQuery } from '@tanstack/react-query'
import { billPaymentKey, fetchPayment, type BillPayment } from '../api'

// The Stripe webhook usually lands within a couple of seconds; BillUpdated tells us sooner, and
// polling covers a phone whose live connection dropped.
const POLL_MS = 2_000

/** A started payment as the API sees it. Pending until the Stripe webhook says otherwise. */
export function usePaymentOutcome(paymentId: string | undefined) {
  return useQuery<BillPayment>({
    queryKey: billPaymentKey(paymentId),
    queryFn:  () => fetchPayment(paymentId ?? ''),
    enabled:  paymentId !== undefined,
    refetchInterval: (query) => (query.state.data?.status === 'Pending' || query.state.data === undefined ? POLL_MS : false),
  })
}
