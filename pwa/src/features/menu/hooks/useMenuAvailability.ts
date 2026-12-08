import { useEffect } from 'react'
import { useQueryClient, type QueryClient } from '@tanstack/react-query'
import * as signalR from '@microsoft/signalr'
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

    const connection = new signalR.HubConnectionBuilder()
      .withUrl(hubUrl(ENDPOINTS.hubs.tableSession), {
        // Read on every (re)connect: the session token is renewed while the page stays open.
        accessTokenFactory: () => useTableSessionStore.getState().token ?? '',
      })
      .withAutomaticReconnect()
      .configureLogging(signalR.LogLevel.Warning)
      .build()

    connection.on('ProductAvailabilityChanged', (productId: unknown, isAvailable: unknown) => {
      if (typeof productId !== 'string' || typeof isAvailable !== 'boolean') return
      applyAvailability(queryClient, qrCode, productId, isAvailable)
    })

    // Changes made while the connection was down never arrive, so read the menu again.
    connection.onreconnected(() => {
      void connection.invoke('JoinMenuAsync')
      void queryClient.invalidateQueries({ queryKey: ['menu', qrCode] })
    })

    let stopped = false
    let retry: ReturnType<typeof setTimeout> | undefined
    const start = async () => {
      try {
        await connection.start()
        await connection.invoke('JoinMenuAsync')
      } catch {
        // The menu still works without live updates; keep trying in the background.
        if (stopped) return
        await connection.stop()
        if (!stopped) retry = setTimeout(() => { void start() }, RETRY_MS)
      }
    }
    void start()

    return () => {
      stopped = true
      clearTimeout(retry)
      void connection.stop()
    }
  }, [enabled, hasSession, qrCode, queryClient])
}
