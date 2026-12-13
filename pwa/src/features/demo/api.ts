import { useQuery } from '@tanstack/react-query'
import { apiClient } from '@shared/api/axios'
import { ENDPOINTS } from '@shared/api/endpoints'

export interface DemoTable {
  name:        string
  menuUrl:     string
  qrPngBase64: string
}

export interface DemoInfo {
  resetTime: string
  timeZone:  string
  tables:    DemoTable[]
}

export function useDemoInfo() {
  return useQuery({
    queryKey: ['demo'],
    queryFn:  async () => (await apiClient.get<DemoInfo>(ENDPOINTS.demo)).data,
    staleTime: 5 * 60_000,
  })
}
