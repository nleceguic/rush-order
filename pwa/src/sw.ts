/// <reference lib="webworker" />
import { clientsClaim } from 'workbox-core'
import { cleanupOutdatedCaches, matchPrecache, precacheAndRoute, type PrecacheEntry } from 'workbox-precaching'
import { NavigationRoute, registerRoute } from 'workbox-routing'
import { CacheFirst, NetworkFirst, NetworkOnly, StaleWhileRevalidate } from 'workbox-strategies'
import { ExpirationPlugin } from 'workbox-expiration'
import { CacheableResponsePlugin } from 'workbox-cacheable-response'

declare const self: ServiceWorkerGlobalScope & { __WB_MANIFEST: (PrecacheEntry | string)[] }

// A new version takes over open tabs at once, as registerSW({ immediate: true }) expects.
void self.skipWaiting()
clientsClaim()

precacheAndRoute(self.__WB_MANIFEST)
cleanupOutdatedCaches()

// Pages come from the network. Without one the app shell starts from the precache, so a guest
// who already opened the table's menu can still read it; every route of the app is in it.
const network = new NetworkOnly()
registerRoute(new NavigationRoute(
  async (options) => {
    try {
      return await network.handle(options)
    } catch {
      return (await matchPrecache('/index.html')) ?? Response.error()
    }
  },
  { denylist: [/^\/api\//, /^\/hubs\//, /^\/ws\//] },
))

// The table behind a QR code and its menu: live data first, the cached copy when the network is
// slow or gone. Without the table the app cannot even place the menu.
registerRoute(
  /\/api\/v1\/(qr|menu\/public)\/.*/i,
  new NetworkFirst({
    cacheName:             'menu-api-cache',
    networkTimeoutSeconds: 3,
    plugins: [
      new ExpirationPlugin({ maxEntries: 50, maxAgeSeconds: 60 * 60 * 24 }),
      new CacheableResponsePlugin({ statuses: [200] }),
    ],
  }),
)

// Product images: instant from cache, refreshed in the background.
registerRoute(
  /\.(png|jpg|jpeg|webp|avif|svg)(\?.*)?$/i,
  new StaleWhileRevalidate({
    cacheName: 'product-images-cache',
    plugins: [
      new ExpirationPlugin({ maxEntries: 150, maxAgeSeconds: 60 * 60 * 24 * 7 }),
      new CacheableResponsePlugin({ statuses: [0, 200] }),
    ],
  }),
)

// Self-hosted fonts never change under the same URL.
registerRoute(
  /\.(woff|woff2|ttf|otf)(\?.*)?$/i,
  new CacheFirst({
    cacheName: 'font-cache',
    plugins: [
      new ExpirationPlugin({ maxEntries: 20, maxAgeSeconds: 60 * 60 * 24 * 365 }),
      new CacheableResponsePlugin({ statuses: [0, 200] }),
    ],
  }),
)

interface PushPayload {
  title: string
  body:  string
  url:   string
  tag:   string
}

function readPayload(event: PushEvent): PushPayload | null {
  try {
    const data = event.data?.json() as Partial<PushPayload> | undefined
    if (typeof data?.title !== 'string' || typeof data.body !== 'string') return null
    return {
      title: data.title,
      body:  data.body,
      url:   typeof data.url === 'string' ? data.url : '/',
      tag:   typeof data.tag === 'string' ? data.tag : 'rush-order',
    }
  } catch {
    return null
  }
}

self.addEventListener('push', (event) => {
  const payload = readPayload(event)
  if (payload === null) return
  event.waitUntil(self.registration.showNotification(payload.title, {
    body:  payload.body,
    tag:   payload.tag,
    icon:  '/icons/icon-192.png',
    data:  { url: payload.url },
  }))
})

// Tapping the notification brings back the tab that is already following the order, or
// opens it. Only same-origin paths are followed.
self.addEventListener('notificationclick', (event) => {
  event.notification.close()
  const raw = (event.notification.data as { url?: unknown } | null)?.url
  const target = new URL(typeof raw === 'string' ? raw : '/', self.location.origin)
  const url = target.origin === self.location.origin ? target.href : self.location.origin + '/'

  event.waitUntil((async () => {
    const windows = await self.clients.matchAll({ type: 'window', includeUncontrolled: true })
    const sameOrder = windows.find((w) => new URL(w.url).pathname === target.pathname)
    if (sameOrder !== undefined) {
      await sameOrder.focus()
      return
    }
    await self.clients.openWindow(url)
  })())
})
