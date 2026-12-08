import { useEffect } from 'react'
import { useQueryClient, type QueryClient } from '@tanstack/react-query'
import type { HubConnection } from '@microsoft/signalr'
import { ENDPOINTS } from '@shared/api/endpoints'
import { hubUrl } from '@shared/api/baseUrl'
import { useTableSessionStore } from '@shared/store/tableSessionStore'
import type { MenuCategory } from '../types'

interface MenuResponse {
  categories: MenuCategory[]
}

const RETRY_MS = 5_000

/** Marks a product available or sold out in every cached copy of this table's menu. */
export function applyAvailability(
  queryClient: QueryClient,
  qrCode:      string,
  productId:   string,
  isAvailable: boolean,
): void {
  queryClient.setQueriesData<MenuResponse>({ queryKey: ['menu', qrCode] }, (menu) => {
    if (menu === undefined) return menu
    return {
      ...menu,
      categories: menu.categories.map((category) => ({
        ...category,
        products: category.products.map((product) =>
          product.id === productId ? { ...product, isAvailable } : product,
        ),
      })),
    }
  })
}

/**
 * Follows the restaurant's menu while the guest reads it, so a dish the kitchen sells out stops
 * being orderable at once instead of failing when the order is sent.
 */
export function useMenuAvailability(qrCode: string, enabled: boolean): void {
  const queryClient = useQueryClient()
  const hasSession  = useTableSessionStore((s) => s.token !== null)

  useEffect(() => {
    if (!enabled || !hasSession) return

    let stopped = false
    let retry: ReturnType<typeof setTimeout> | undefined
    let connection: HubConnection | undefined

    const connect = async () => {
      // Live updates are a refinement of a menu that is already on screen, so the client
      // library is fetched after it instead of delaying the first paint of the dishes.
      const signalR = await import('@microsoft/signalr')
      if (stopped) return
      const hub = new signalR.HubConnectionBuilder()
        .withUrl(hubUrl(ENDPOINTS.hubs.tableSession), {
          // Read on every (re)connect: the session token is renewed while the page stays open.
          accessTokenFactory: () => useTableSessionStore.getState().token ?? '',
        })
        .withAutomaticReconnect()
        .configureLogging(signalR.LogLevel.Warning)
        .build()
      connection = hub

      hub.on('ProductAvailabilityChanged', (productId: unknown, isAvailable: unknown) => {
        if (typeof productId !== 'string' || typeof isAvailable !== 'boolean') return
        applyAvailability(queryClient, qrCode, productId, isAvailable)
      })

      // Changes made while the connection was down never arrive, so read the menu again.
      hub.onreconnected(() => {
        void hub.invoke('JoinMenuAsync')
        void queryClient.invalidateQueries({ queryKey: ['menu', qrCode] })
      })

      const start = async () => {
        try {
          await hub.start()
          await hub.invoke('JoinMenuAsync')
        } catch {
          // The menu still works without live updates; keep trying in the background.
          if (stopped) return
          await hub.stop()
          if (!stopped) retry = setTimeout(() => { void start() }, RETRY_MS)
        }
      }
      await start()
    }
    // Without the library (offline, say) the menu simply stays without live updates.
    connect().catch(() => undefined)

    return () => {
      stopped = true
      clearTimeout(retry)
      void connection?.stop()
    }
  }, [enabled, hasSession, qrCode, queryClient])
}
