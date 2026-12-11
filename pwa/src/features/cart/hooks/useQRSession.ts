import { useEffect, useRef } from 'react'
import { renewTableSession } from '@shared/api/tableSession'
import { useTableSessionStore, type TableSessionEndReason } from '@shared/store/tableSessionStore'

interface UseQRSessionOptions {
  qrCode:           string
  // The session the backend opened when it resolved the QR code; undefined until it answers.
  sessionToken:     string | undefined
  sessionExpiresAt: string | undefined
  onWarning:        () => void
  // While true the inactivity timer is held: a guest waiting for the kitchen on the tracking
  // screen does not touch the phone, and must not find the session gone when the food is ready.
  keepAlive?:       boolean
}

const WARN_MS         = 25 * 60 * 1000
const EXPIRE_MS       = 30 * 60 * 1000
const RENEW_BEFORE_MS = 2 * 60 * 1000
// However the times come out, a session is never renewed more often than this.
const MIN_RENEW_DELAY_MS = 30 * 1000

/**
 * Owns the guest's table session: stores the token the QR response carries (the API client
 * sends it on order and payment requests), renews it shortly before it expires, and ends it
 * after 30 minutes without any interaction (unless held open). Returns why the session ended, if it did.
 */
export function useQRSession({
  qrCode, sessionToken, sessionExpiresAt, onWarning, keepAlive = false,
}: UseQRSessionOptions): TableSessionEndReason | null {
  const start     = useTableSessionStore((s) => s.start)
  const end       = useTableSessionStore((s) => s.end)
  const expiresAt = useTableSessionStore((s) => s.expiresAt)
  const endedBy   = useTableSessionStore((s) => s.endedBy)

  // The store may still hold a session this tab ended earlier; until the fresh one from the QR
  // response is stored, that old state must not show up as "ended".
  const startedTokenRef = useRef<string | null>(null)

  useEffect(() => {
    if (sessionToken !== undefined && sessionExpiresAt !== undefined) {
      start(qrCode, sessionToken, sessionExpiresAt)
      startedTokenRef.current = sessionToken
    }
  }, [qrCode, sessionToken, sessionExpiresAt, start])

  useEffect(() => {
    if (expiresAt === null) return
    const delay = Math.max(MIN_RENEW_DELAY_MS, new Date(expiresAt).getTime() - Date.now() - RENEW_BEFORE_MS)
    // A failed renewal is not lost: the next order request gets a 401 and renews again, and
    // a renewal that fails for good marks the session ended.
    const timer = setTimeout(() => { renewTableSession().catch(() => undefined) }, delay)
    return () => clearTimeout(timer)
  }, [expiresAt])

  const lastActivityRef = useRef(Date.now())
  const warnedRef       = useRef(false)

  useEffect(() => {
    const reset = () => {
      lastActivityRef.current = Date.now()
      warnedRef.current       = false
    }
    const events = ['click', 'touchstart', 'scroll', 'keydown'] as const
    events.forEach((e) => window.addEventListener(e, reset, { passive: true }))
    return () => events.forEach((e) => window.removeEventListener(e, reset))
  }, [])

  useEffect(() => {
    if (endedBy !== null) return
    const timer = setInterval(() => {
      if (keepAlive) {
        lastActivityRef.current = Date.now()
        warnedRef.current       = false
        return
      }
      const elapsed = Date.now() - lastActivityRef.current
      if (elapsed >= EXPIRE_MS) {
        end('inactive')
      } else if (elapsed >= WARN_MS && !warnedRef.current) {
        warnedRef.current = true
        onWarning()
      }
    }, 60_000)
    return () => clearInterval(timer)
  }, [endedBy, end, onWarning, keepAlive])

  if (sessionToken === undefined || startedTokenRef.current !== sessionToken) return null
  return endedBy
}
