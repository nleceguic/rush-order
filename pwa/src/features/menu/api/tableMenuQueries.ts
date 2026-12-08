import type { QueryClient } from '@tanstack/react-query'
import { apiClient, unwrapEnvelope } from '@shared/api/axios'

export const qrQueryKey   = (token: string) => ['qr', token]
export const qrUrl        = (token: string) => `/v1/qr/${token}`
export const menuQueryKey = (token: string, locale: string) => ['menu', token, locale]
export const menuUrl      = (token: string, locale: string) => `/v1/menu/public/${token}?locale=${locale}`

/** Started by public/early-menu.js while the app downloads. */
interface EarlyMenu {
  token:  string
  locale: string
  qr:     Promise<unknown>
  menu:   Promise<unknown>
}

declare global {
  interface Window { __earlyMenu?: EarlyMenu }
}

/**
 * Hands the table and menu requested with the page to the query cache, so the screen's own
 * queries find the answers under their keys instead of asking again. Should one have failed,
 * the API client asks once more, so the screen sees the same errors it would on its own.
 */
export function prefetchTableMenu(client: QueryClient, locale: string): void {
  const early = window.__earlyMenu
  if (early === undefined) return
  delete window.__earlyMenu

  void client.prefetchQuery({ queryKey: qrQueryKey(early.token), queryFn: () => answer(early.qr, qrUrl(early.token)) })
  // The app may have settled on another language than the page guessed; that menu is no use.
  if (early.locale !== locale) return
  void client.prefetchQuery({
    queryKey: menuQueryKey(early.token, locale),
    queryFn:  () => answer(early.menu, menuUrl(early.token, locale)),
  })
}

async function answer(early: Promise<unknown>, url: string): Promise<unknown> {
  try {
    return unwrapEnvelope(await early)
  } catch {
    return (await apiClient.get<unknown>(url)).data
  }
}
