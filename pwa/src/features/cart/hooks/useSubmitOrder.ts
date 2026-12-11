import { useRef, useState } from 'react'
import { isAxiosError } from 'axios'
import { useTranslation } from 'react-i18next'
import type { TFunction } from 'i18next'
import { useNavigate, useParams } from 'react-router-dom'
import { useQueryClient } from '@tanstack/react-query'
import { apiClient } from '@shared/api/axios'
import { ENDPOINTS } from '@shared/api/endpoints'
import { useAuthStore } from '@shared/store/authStore'
import { useCartStore } from '@shared/store/cartStore'
import type { CompletedOrder } from '@shared/types'
import { buildOrderRequest, cartTotals, type PayTiming } from '../utils/order'
import { tableOrdersKey } from './useTableOrders'

interface CreateOrderResponse {
  orderId:          string
  orderNumber:      string
  estimatedReadyAt: string | null
}

/** Says why the order did not go through; the cart is untouched either way. */
export function orderErrorMessage(error: unknown, t: TFunction): string {
  if (!isAxiosError(error)) return t('cart.error.generic')
  const status = error.response?.status
  if (status === undefined) return t('cart.error.offline')
  if (status === 429) return t('tableSession.rateLimited')
  if (status === 401 || status === 403) return t('cart.error.session')
  if (status === 400 || status === 404 || status === 422) return t('cart.error.rejected')
  return t('cart.error.generic')
}

function minutesUntil(iso: string | null): number | undefined {
  if (iso === null) return undefined
  const minutes = Math.round((new Date(iso).getTime() - Date.now()) / 60_000)
  return minutes > 0 ? minutes : undefined
}

interface SubmitInput {
  tableId:        string
  vatRate:        number
  payTiming:      PayTiming
  redeemedPoints: number
}

/**
 * Sends the cart to the kitchen as a new order on the table, then opens tracking, or the table's
 * bill with that order's dishes picked when the guest pays now. A failure leaves the cart as it was and says why.
 */
export function useSubmitOrder() {
  const { t } = useTranslation()
  const navigate    = useNavigate()
  const { qrToken = '' } = useParams<{ qrToken: string }>()
  const queryClient = useQueryClient()
  const [submitting, setSubmitting] = useState(false)
  const [error, setError]           = useState<string | null>(null)
  // Set the moment the order is taken, before the cart empties for the next round: the cart
  // screen keeps showing what was sent until tracking opens, instead of flashing empty.
  const sent = useRef(false)

  const submit = async ({ tableId, vatRate, payTiming, redeemedPoints }: SubmitInput) => {
    const cart = useCartStore.getState()
    if (cart.items.length === 0 || submitting) return

    setSubmitting(true)
    setError(null)
    try {
      const { data } = await apiClient.post<CreateOrderResponse>(
        ENDPOINTS.orders.base,
        buildOrderRequest(tableId, cart.items, cart.notes, redeemedPoints),
      )

      const estimatedMinutes = minutesUntil(data.estimatedReadyAt)
      const completed: CompletedOrder = {
        id:        data.orderId,
        number:    data.orderNumber,
        round:     cart.round,
        items:     [...cart.items],
        total:     cartTotals(cart.items, vatRate, redeemedPoints / 100).total,
        createdAt: new Date().toISOString(),
        ...(estimatedMinutes !== undefined ? { estimatedMinutes } : {}),
      }

      // The server has taken the points off the balance; mirror it so the next round does not
      // offer points that are already spent.
      const user = useAuthStore.getState().user
      if (redeemedPoints > 0 && user !== null) {
        useAuthStore.getState().updateUser({ loyaltyPoints: user.loyaltyPoints - redeemedPoints })
      }

      sent.current = true
      cart.nextRound(completed)
      void queryClient.invalidateQueries({ queryKey: tableOrdersKey(tableId) })
      void navigate(payTiming === 'now' ? `/menu/${qrToken}/bill?order=${data.orderId}` : `/menu/${qrToken}/orders/${data.orderId}`)
    } catch (err) {
      setError(orderErrorMessage(err, t))
    } finally {
      setSubmitting(false)
    }
  }

  return { submit, submitting, error, sent }
}
