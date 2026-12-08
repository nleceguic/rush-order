import { useQuery } from '@tanstack/react-query'
import { apiClient } from '@shared/api/axios'
import { ENDPOINTS } from '@shared/api/endpoints'
import type { Tracking } from '../utils/status'

export const trackingKey = (orderId: string) => ['tracking', orderId] as const

/**
 * The order as the server has it. Live changes are written into this cache by
 * useTableLiveUpdates; the query itself runs on open, on reconnection and when the guest
 * comes back to the tab, so a change missed while away is never lost.
 */
export function useOrderTracking(orderId: string) {
  return useQuery<Tracking>({
    queryKey: trackingKey(orderId),
    queryFn:  async () => {
      const { data } = await apiClient.get<Tracking>(ENDPOINTS.tracking.order(orderId))
      return data
    },
    enabled: orderId.length > 0,
  })
}
