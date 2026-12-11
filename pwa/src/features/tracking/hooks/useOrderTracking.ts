import { useState, useEffect, useRef } from 'react'
import { useQuery } from '@tanstack/react-query'
import * as signalR from '@microsoft/signalr'
import { apiClient } from '@shared/api/axios'
import { ENDPOINTS } from '@shared/api/endpoints'

/** The four steps the diner sees. Several backend statuses collapse into one step. */
export type OrderStatus = 'New' | 'Preparing' | 'Ready' | 'Served'

/** RushOrder.Domain.Enums.OrderStatus, serialised as a string by the API. */
type BackendOrderStatus =
  | 'Pending' | 'Confirmed' | 'Preparing' | 'Ready' | 'Served' | 'Paid' | 'Cancelled'

export interface TrackingItem {
  id:       string
  name:     string
  quantity: number
}

interface TrackingResponse {
  id:               string
  number:           string
  status:           BackendOrderStatus
  estimatedReadyAt: string | null
  createdAt:        string
  items:            TrackingItem[]
}

export function toTrackingStep(status: BackendOrderStatus): OrderStatus {
  switch (status) {
    case 'Preparing': return 'Preparing'
    case 'Ready':     return 'Ready'
    case 'Served':
    case 'Paid':      return 'Served'
    default:          return 'New'
  }
}

function minutesUntil(iso: string | null): number | null {
  if (iso === null) return null
  return Math.max(0, Math.round((new Date(iso).getTime() - Date.now()) / 60_000))
}

export function useOrderTracking(orderId: string, trackingToken: string | null) {
  const [status,     setStatus]    = useState<OrderStatus>('New')
  const [cancelled,  setCancelled] = useState(false)
  const [estimated,  setEstimated] = useState<number | null>(null)
  const [elapsedSec, setElapsed]   = useState(0)
  const startRef = useRef<number | null>(null)

  const enabled = orderId.length > 0 && trackingToken !== null

  const { data: initial, isLoading, isError } = useQuery<TrackingResponse>({
    queryKey: ['tracking', orderId],
    queryFn: () =>
      apiClient
        .get<TrackingResponse>(ENDPOINTS.tracking.order(orderId, trackingToken ?? ''))
        .then((r) => r.data),
    enabled,
    staleTime: Infinity,
    refetchOnWindowFocus: false,
  })

  // Sync initial data
  useEffect(() => {
    if (initial === undefined) return
    setStatus(toTrackingStep(initial.status))
    setCancelled(initial.status === 'Cancelled')
    setEstimated(minutesUntil(initial.estimatedReadyAt))
    startRef.current = new Date(initial.createdAt).getTime()
  }, [initial])

  // Elapsed timer
  useEffect(() => {
    const tick = setInterval(() => {
      if (startRef.current !== null) {
        setElapsed(Math.floor((Date.now() - startRef.current) / 1000))
      }
    }, 1000)
    return () => clearInterval(tick)
  }, [])

  // SignalR — OrderTrackingHub is anonymous; the tracking token admits the
  // connection to the order:{id} group (JoinOrderTrackingAsync).
  useEffect(() => {
    if (!enabled || trackingToken === null) return

    const conn = new signalR.HubConnectionBuilder()
      .withUrl(ENDPOINTS.hubs.orderTracking)
      .withAutomaticReconnect()
      .configureLogging(signalR.LogLevel.Warning)
      .build()

    const join = () => conn.invoke('JoinOrderTrackingAsync', orderId, trackingToken)

    conn.on('OrderStatusUpdated', (newStatus: BackendOrderStatus, _message: string, minutes: number | null) => {
      setStatus(toTrackingStep(newStatus))
      setCancelled(newStatus === 'Cancelled')
      if (minutes !== null) setEstimated(minutes)
    })

    conn.on('OrderReady', () => setStatus('Ready'))

    conn.on('EtaUpdated', (id: string, estimatedReadyAt: string) => {
      if (id === orderId) setEstimated(minutesUntil(estimatedReadyAt))
    })

    // Groups don't survive a reconnect: join again on the new connection.
    conn.onreconnected(() => { void join() })

    void conn.start().then(join)
    return () => { void conn.stop() }
  }, [enabled, orderId, trackingToken])

  return {
    initial, isLoading, isError,
    status, cancelled,
    estimatedMinutes: estimated,
    items: initial?.items ?? [],
    elapsedSec,
  }
}
