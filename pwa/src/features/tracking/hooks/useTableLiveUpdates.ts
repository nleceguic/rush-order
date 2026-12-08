import { useEffect, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import * as signalR from '@microsoft/signalr'
import { ENDPOINTS } from '@shared/api/endpoints'
import { hubUrl } from '@shared/api/baseUrl'
import { useTableSessionStore } from '@shared/store/tableSessionStore'
import { tableOrdersKey } from '@features/cart/hooks/useTableOrders'
import { applyServiceRequest, serviceRequestsKey, type ServiceRequest } from '@features/menu/hooks/useServiceRequests'
import { billKey } from '@features/payment/api'
import { applyStatusChange, type OrderStatus, type Tracking } from '../utils/status'
import { trackingKey } from './useOrderTracking'

export type LiveState = 'connecting' | 'live' | 'reconnecting'

interface StatusChanged {
  orderId:          string
  status:           OrderStatus
  changedAt:        string
  estimatedReadyAt: string | null
}

// Keep trying for as long as the screen is open: a phone that loses coverage for a minute must
// pick up again on its own. Quick at first, then every few seconds.
const RETRY_DELAYS_MS = [0, 1_000, 2_000, 3_000]
const STEADY_RETRY_MS = 5_000

export const retryPolicy: signalR.IRetryPolicy = {
  nextRetryDelayInMilliseconds: ({ previousRetryCount }) =>
    RETRY_DELAYS_MS[previousRetryCount] ?? STEADY_RETRY_MS,
}

/**
 * Listens to everything that happens at the table while the tracking or bill screen is open:
 * order status and estimate changes, the waiter's answer to a call and payments towards the
 * bill. Whenever the connection is
 * (re)established, it reads the full state again, since anything sent while it was down is gone.
 */
export function useTableLiveUpdates(tableId: string | undefined): LiveState {
  const queryClient = useQueryClient()
  const hasSession  = useTableSessionStore((s) => s.token !== null)
  const [state, setState] = useState<LiveState>('connecting')

  useEffect(() => {
    if (tableId === undefined || !hasSession) return

    const refreshAll = () => {
      void queryClient.invalidateQueries({ queryKey: ['tracking'] })
      void queryClient.invalidateQueries({ queryKey: tableOrdersKey(tableId) })
      void queryClient.invalidateQueries({ queryKey: serviceRequestsKey(tableId) })
      void queryClient.invalidateQueries({ queryKey: billKey(tableId) })
      void queryClient.invalidateQueries({ queryKey: ['bill-payment'] })
    }

    const connection = new signalR.HubConnectionBuilder()
      .withUrl(hubUrl(ENDPOINTS.hubs.tableSession), {
        // Read on every (re)connect: the session token is renewed while the page stays open.
        accessTokenFactory: () => useTableSessionStore.getState().token ?? '',
      })
      .withAutomaticReconnect(retryPolicy)
      .configureLogging(signalR.LogLevel.Warning)
      .build()

    connection.on('OrderStatusChanged', (update: StatusChanged) => {
      queryClient.setQueryData<Tracking>(trackingKey(update.orderId), (t) => t && applyStatusChange(t, update))
      void queryClient.invalidateQueries({ queryKey: tableOrdersKey(tableId) })
    })

    connection.on('OrderEstimateChanged', (orderId: string, estimatedReadyAt: string) => {
      queryClient.setQueryData<Tracking>(trackingKey(orderId), (t) => t && { ...t, estimatedReadyAt })
    })

    // Carries no figures: read the bill and any payment under way again.
    connection.on('BillUpdated', () => {
      void queryClient.invalidateQueries({ queryKey: billKey(tableId) })
      void queryClient.invalidateQueries({ queryKey: ['bill-payment'] })
      void queryClient.invalidateQueries({ queryKey: tableOrdersKey(tableId) })
    })

    const onRequest = (request: ServiceRequest) => { applyServiceRequest(queryClient, request) }
    connection.on('ServiceRequestCreated', onRequest)
    connection.on('ServiceRequestUpdated', onRequest)

    let stopped = false
    let retry: ReturnType<typeof setTimeout> | undefined

    const start = async () => {
      clearTimeout(retry)
      if (stopped || connection.state !== signalR.HubConnectionState.Disconnected) return
      try {
        await connection.start()
        await connection.invoke('JoinTableAsync')
        setState('live')
        refreshAll()
      } catch {
        if (stopped) return
        setState('reconnecting')
        await connection.stop()
        if (!stopped) retry = setTimeout(() => { void start() }, STEADY_RETRY_MS)
      }
    }

    connection.onreconnecting(() => { setState('reconnecting') })
    connection.onreconnected(() => {
      void connection.invoke('JoinTableAsync').then(
        () => { setState('live'); refreshAll() },
        () => { void connection.stop() },
      )
    })
    // Only reached when the connection is stopped or a rejoin failed: start over.
    connection.onclose(() => {
      if (stopped) return
      setState('reconnecting')
      retry = setTimeout(() => { void start() }, STEADY_RETRY_MS)
    })

    // The browser knows the network is back before the retry timer does.
    const onOnline = () => { void start() }
    window.addEventListener('online', onOnline)

    void start()

    return () => {
      stopped = true
      clearTimeout(retry)
      window.removeEventListener('online', onOnline)
      void connection.stop()
    }
  }, [tableId, hasSession, queryClient])

  return state
}
