import { useGet } from '@shared/hooks/useApi'
import type { MenuCategory } from '../types'
import { menuQueryKey, menuUrl } from '../api/tableMenuQueries'

interface MenuResponse {
  categories: MenuCategory[]
}

// The public menu is addressed by the table QR code, the same code the guest scanned.
// Dish photos load lazily as they scroll in: fetching them up front would compete with the
// menu itself for a phone's bandwidth.
export function useMenu(qrCode: string | undefined, locale = 'es') {
  return useGet<MenuResponse>(
    menuQueryKey(qrCode ?? '', locale),
    qrCode !== undefined ? menuUrl(qrCode, locale) : '',
    { enabled: qrCode !== undefined, staleTime: 1000 * 60 * 5 },
  )
}
