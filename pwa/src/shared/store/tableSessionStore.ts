import { create } from 'zustand'
import { persist, createJSONStorage } from 'zustand/middleware'

// Why a table session ended, so the screen can tell the guest what to do next.
export type TableSessionEndReason = 'expired' | 'invalidQr' | 'inactive'

/**
 * When the session expires by this device's clock. The server's time cannot be compared with a
 * phone whose clock is off: a clock a few minutes ahead would see every new session as already
 * expired and renew it in a loop. The token says how long it lasts, which is the same on any clock.
 */
export function localExpiry(token: string, serverExpiresAt: string, now = Date.now()): string {
  try {
    const payload = JSON.parse(atob(token.split('.')[1]!.replace(/-/g, '+').replace(/_/g, '/'))) as { exp?: unknown; nbf?: unknown }
    if (typeof payload.exp === 'number' && typeof payload.nbf === 'number' && payload.exp > payload.nbf) {
      return new Date(now + (payload.exp - payload.nbf) * 1000).toISOString()
    }
  } catch {
    // Not a token this app can read: fall back on the server's time.
  }
  return serverExpiresAt
}

interface TableSessionState {
  qrCode:    string | null
  token:     string | null
  // By this device's clock; see localExpiry.
  expiresAt: string | null
  endedBy:   TableSessionEndReason | null

  start: (qrCode: string, token: string, expiresAt: string) => void
  renew: (token: string, expiresAt: string) => void
  end:   (reason: TableSessionEndReason) => void
}

// Lives in sessionStorage, like the cart: the session belongs to this tab and this table.
export const useTableSessionStore = create<TableSessionState>()(
  persist(
    (set) => ({
      qrCode:    null,
      token:     null,
      expiresAt: null,
      endedBy:   null,

      start: (qrCode, token, expiresAt) => set({ qrCode, token, expiresAt: localExpiry(token, expiresAt), endedBy: null }),
      renew: (token, expiresAt)         => set({ token, expiresAt: localExpiry(token, expiresAt), endedBy: null }),
      end:   (reason)                   => set({ token: null, expiresAt: null, endedBy: reason }),
    }),
    {
      name:    'rush-order-table-session',
      storage: createJSONStorage(() => sessionStorage),
    },
  ),
)
