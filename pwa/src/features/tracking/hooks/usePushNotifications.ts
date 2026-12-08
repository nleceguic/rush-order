import { useCallback, useEffect, useState } from 'react'
import { isAxiosError } from 'axios'
import { useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { apiClient } from '@shared/api/axios'
import { ENDPOINTS } from '@shared/api/endpoints'

/**
 * Why the switch can or cannot be used here:
 * - `ios-install`: Safari on iPhone/iPad only delivers web push to an app on the home screen.
 * - `unsupported`: the browser has no web push at all.
 * - `unavailable`: this server has no VAPID keys, so nothing would ever be sent.
 * - `denied`: the guest blocked notifications for the site; only the browser settings undo it.
 * - `error`: the server could not be asked whether push is on; the guest can try again.
 */
export type PushAvailability =
  | 'checking' | 'ready' | 'ios-install' | 'unsupported' | 'unavailable' | 'denied' | 'error'

const STORAGE_PREFIX = 'rush-order-push:'

export function isIos(nav: Navigator = navigator): boolean {
  return /iPad|iPhone|iPod/.test(nav.userAgent) || (nav.platform === 'MacIntel' && nav.maxTouchPoints > 1)
}

export function isStandalone(): boolean {
  return window.matchMedia('(display-mode: standalone)').matches
    || (navigator as Navigator & { standalone?: boolean }).standalone === true
}

function supportsPush(): boolean {
  return 'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window
}

/** The VAPID public key comes as URL-safe base64; PushManager wants the raw bytes. */
export function base64UrlToBytes(value: string): Uint8Array<ArrayBuffer> {
  const padded = (value + '='.repeat((4 - (value.length % 4)) % 4)).replace(/-/g, '+').replace(/_/g, '/')
  const raw = atob(padded)
  const bytes = new Uint8Array(new ArrayBuffer(raw.length))
  for (let i = 0; i < raw.length; i++) bytes[i] = raw.charCodeAt(i)
  return bytes
}

async function registration(): Promise<ServiceWorkerRegistration> {
  const reg = await navigator.serviceWorker.getRegistration()
  if (reg === undefined) throw new Error('No service worker is registered.')
  return reg
}

/**
 * The "tell me when it's ready" switch for one order. Turning it on asks for permission,
 * subscribes the browser and hands the subscription to the API; the API sends one push when
 * the order is ready and then forgets it.
 */
export function usePushNotifications(orderId: string) {
  const { i18n } = useTranslation()
  const storageKey = STORAGE_PREFIX + orderId
  const browserCanPush = (!isIos() || isStandalone()) && supportsPush()

  const publicKey = useQuery<string | null>({
    queryKey: ['web-push-public-key'],
    queryFn:  async () => {
      try {
        const { data } = await apiClient.get<{ publicKey: string }>(ENDPOINTS.webPush.publicKey)
        return data.publicKey
      } catch (error) {
        if (isAxiosError(error) && error.response?.status === 404) return null
        throw error
      }
    },
    enabled:   browserCanPush,
    staleTime: Infinity,
  })

  const [permission, setPermission] = useState<NotificationPermission>(
    () => ('Notification' in window ? Notification.permission : 'default'),
  )
  const [enabled, setEnabled] = useState(false)
  const [busy, setBusy]       = useState(false)
  const [failed, setFailed]   = useState(false)

  // On by default only when this browser still holds the subscription it gave for this order.
  useEffect(() => {
    if (!browserCanPush || localStorage.getItem(storageKey) === null) return
    let cancelled = false
    void registration()
      .then((reg) => reg.pushManager.getSubscription())
      .then((sub) => { if (!cancelled) setEnabled(sub !== null && sub.endpoint === localStorage.getItem(storageKey)) })
      .catch(() => undefined)
    return () => { cancelled = true }
  }, [browserCanPush, storageKey])

  let availability: PushAvailability
  if (isIos() && !isStandalone()) availability = 'ios-install'
  else if (!browserCanPush) availability = 'unsupported'
  else if (publicKey.isError) availability = 'error'
  else if (publicKey.isPending) availability = 'checking'
  else if (publicKey.data === null) availability = 'unavailable'
  else if (permission === 'denied') availability = 'denied'
  else availability = 'ready'

  const turnOn = useCallback(async () => {
    const key = publicKey.data
    if (key === null || key === undefined) return
    const result = await Notification.requestPermission()
    setPermission(result)
    if (result !== 'granted') return

    const reg = await registration()
    const sub = await reg.pushManager.getSubscription()
      ?? await reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: base64UrlToBytes(key) })
    const json = sub.toJSON()
    await apiClient.put(ENDPOINTS.tracking.pushSubscription(orderId), {
      endpoint: json.endpoint,
      keys:     json.keys,
      language: i18n.resolvedLanguage ?? 'es',
    })
    localStorage.setItem(storageKey, sub.endpoint)
    setEnabled(true)
  }, [publicKey.data, orderId, storageKey, i18n.resolvedLanguage])

  const turnOff = useCallback(async () => {
    const endpoint = localStorage.getItem(storageKey)
    if (endpoint !== null) {
      await apiClient.delete(ENDPOINTS.tracking.pushSubscription(orderId), { params: { endpoint } })
    }
    localStorage.removeItem(storageKey)
    setEnabled(false)
  }, [orderId, storageKey])

  const toggle = useCallback(async () => {
    if (busy || availability !== 'ready') return
    setBusy(true)
    setFailed(false)
    try {
      await (enabled ? turnOff() : turnOn())
    } catch {
      setFailed(true)
    } finally {
      setBusy(false)
    }
  }, [busy, availability, enabled, turnOff, turnOn])

  return { availability, enabled, busy, failed, toggle, retry: () => { void publicKey.refetch() } }
}
