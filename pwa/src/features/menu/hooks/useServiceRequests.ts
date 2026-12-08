import { useQuery, type QueryClient } from '@tanstack/react-query'
import { apiClient } from '@shared/api/axios'
import { ENDPOINTS } from '@shared/api/endpoints'

export type ServiceRequestType   = 'CallWaiter' | 'RequestBill'
export type ServiceRequestStatus = 'Pending' | 'Acknowledged' | 'Resolved'

export interface ServiceRequest {
  id:        string
  tableId:   string
  type:      ServiceRequestType
  status:    ServiceRequestStatus
  createdAt: string
}

export const serviceRequestsKey = (tableId: string | undefined) => ['service-requests', tableId] as const

/** Puts a request the server sent into the table's open list, or takes it out once resolved. */
export function applyServiceRequest(queryClient: QueryClient, request: ServiceRequest): void {
  queryClient.setQueryData<ServiceRequest[]>(serviceRequestsKey(request.tableId), (open) => {
    const others = (open ?? []).filter((r) => r.id !== request.id)
    return request.status === 'Resolved' ? others : [...others, request]
  })
}

/** What the table is still waiting on: the waiter, the bill, or nothing. */
export function useTableServiceRequests(tableId: string | undefined) {
  return useQuery<ServiceRequest[]>({
    queryKey: serviceRequestsKey(tableId),
    queryFn:  async () => {
      const { data } = await apiClient.get<ServiceRequest[]>(ENDPOINTS.tables.serviceRequests(tableId ?? ''))
      return data
    },
    enabled: tableId !== undefined,
  })
}
