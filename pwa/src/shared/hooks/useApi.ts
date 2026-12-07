import { useQuery, type UseQueryOptions } from '@tanstack/react-query'
import { apiClient } from '@shared/api/axios'
import type { AxiosError } from 'axios'
import type { ApiError } from '@shared/types'

export function useGet<TData>(
  key:      unknown[],
  url:      string,
  options?: Omit<UseQueryOptions<TData, AxiosError<ApiError>>, 'queryKey' | 'queryFn'>,
) {
  return useQuery<TData, AxiosError<ApiError>>({
    queryKey: key,
    queryFn:  async () => {
      const { data } = await apiClient.get<TData>(url)
      return data
    },
    ...options,
  })
}
