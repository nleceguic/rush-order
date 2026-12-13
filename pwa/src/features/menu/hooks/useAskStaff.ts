import { useMutation, useQueryClient } from '@tanstack/react-query'
import { apiClient } from '@shared/api/axios'
import { ENDPOINTS } from '@shared/api/endpoints'
import { applyServiceRequest, type ServiceRequest, type ServiceRequestType } from './useServiceRequests'

// The backend returns the open request instead of a new one when the table already has one,
// so pressing again after a reload does not page the staff twice.
export function useAskStaff(tableId: string | undefined, type: ServiceRequestType) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async () => {
      if (tableId === undefined) throw new Error('The table is not known yet.')
      const { data } = await apiClient.post<ServiceRequest>(ENDPOINTS.serviceRequests.create, { tableId, type })
      return data
    },
    onSuccess: (request) => { applyServiceRequest(queryClient, request) },
  })
}
