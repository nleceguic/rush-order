import { matchPath } from 'react-router-dom'
import i18next from 'i18next'
import type { QueryClient } from '@tanstack/react-query'
import { apiClient } from '@shared/api/axios'

export const qrQueryKey   = (token: string) => ['qr', token]
export const qrUrl        = (token: string) => `/v1/qr/${token}`
export const menuQueryKey = (token: string, locale: string) => ['menu', token, locale]
export const menuUrl      = (token: string, locale: string) => `/v1/menu/public/${token}?locale=${locale}`

/** The language the menu is asked for: the one the guest reads the app in. */
export const menuLocale = () => i18next.resolvedLanguage ?? 'es'

/**
 * A guest who opens a table link waits on two requests before seeing any dish. Starting them
 * while the app is still booting, instead of once the screen has mounted, takes the whole
 * boot off that wait. The screen's own queries pick the answers up under the same keys.
 */
export function prefetchTableMenu(client: QueryClient, pathname: string): void {
  const token = matchPath('/menu/:qrToken/*', pathname)?.params.qrToken
  if (token === undefined || token === '') return
  const locale = menuLocale()
  const get = (url: string) => async () => (await apiClient.get<unknown>(url)).data
  void client.prefetchQuery({ queryKey: qrQueryKey(token), queryFn: get(qrUrl(token)) })
  void client.prefetchQuery({ queryKey: menuQueryKey(token, locale), queryFn: get(menuUrl(token, locale)) })
}
