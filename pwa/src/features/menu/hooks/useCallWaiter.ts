import { useMutation, useQueryClient } from '@tanstack/react-query'
import { apiClient } from '@shared/api/axios'
import { ENDPOINTS } from '@shared/api/endpoints'
import { applyServiceRequest, type ServiceRequest } from './useServiceRequests'

// The backend returns the open request instead of a new one when the table already has one,
// so pressing again after a reload does not page the waiter twice.
export function useCallWaiter(tableId: string | undefined) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async () => {
      if (tableId === undefined) throw new Error('The table is not known yet.')
      const { data } = await apiClient.post<ServiceRequest>(ENDPOINTS.serviceRequests.create, { tableId, type: 'CallWaiter' })
      return data
    },
    onSuccess: (request) => { applyServiceRequest(queryClient, request) },
  })
}
