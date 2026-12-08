import { useQuery } from '@tanstack/react-query'
import { apiClient } from '@shared/api/axios'
import { ENDPOINTS } from '@shared/api/endpoints'

export interface TableOrderItem {
  id:        string
  name:      string
  quantity:  number
  modifiers: string[]
  lineTotal: number
}

export interface TableOrder {
  id:          string
  orderNumber: string
  status:      string
  total:       number
  createdAt:   string
  items:       TableOrderItem[]
}

export const tableOrdersKey = (tableId: string | undefined) => ['table-orders', tableId] as const

/** The orders on the table that are not paid yet: the rounds of its open bill. */
export function useTableOrders(tableId: string | undefined) {
  return useQuery<TableOrder[]>({
    queryKey: tableOrdersKey(tableId),
    queryFn:  async () => {
      const { data } = await apiClient.get<TableOrder[]>(ENDPOINTS.tables.activeOrders(tableId ?? ''))
      return data
    },
    enabled: tableId !== undefined,
    // Another guest at the table may order at any moment; ask again whenever the cart opens.
    staleTime: 0,
  })
}
