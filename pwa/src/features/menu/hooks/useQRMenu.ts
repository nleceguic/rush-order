import { useEffect } from 'react'
import { useGet } from '@shared/hooks/useApi'
import { useCartStore } from '@shared/store/cartStore'
import type { QRData } from '../types'
import { qrQueryKey, qrUrl } from '../api/tableMenuQueries'

export function useQRMenu(token: string) {
  const setTableId      = useCartStore((s) => s.setTableId)
  const setRestaurantId = useCartStore((s) => s.setRestaurantId)

  const query = useGet<QRData>(
    qrQueryKey(token),
    qrUrl(token),
    {
      enabled:   token.length > 0,
      staleTime: Infinity,
      // A code the server refused will not start working on a second try; a dropped
      // connection or a server error might.
      retry: (failures, error) =>
        navigator.onLine && (error.response === undefined || error.response.status >= 500) && failures < 1,
    },
  )

  useEffect(() => {
    const tableId = query.data?.tableId
    if (tableId !== undefined) setTableId(tableId)
  }, [query.data?.tableId, setTableId])

  useEffect(() => {
    const restaurantId = query.data?.restaurantId
    if (restaurantId !== undefined) setRestaurantId(restaurantId)
  }, [query.data?.restaurantId, setRestaurantId])

  return query
}
