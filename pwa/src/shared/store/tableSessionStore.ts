import { create } from 'zustand'
import { persist, createJSONStorage } from 'zustand/middleware'

// Why a table session ended, so the screen can tell the guest what to do next.
export type TableSessionEndReason = 'expired' | 'invalidQr' | 'inactive'

interface TableSessionState {
  qrCode:    string | null
  token:     string | null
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

      start: (qrCode, token, expiresAt) => set({ qrCode, token, expiresAt, endedBy: null }),
      renew: (token, expiresAt)         => set({ token, expiresAt, endedBy: null }),
      end:   (reason)                   => set({ token: null, expiresAt: null, endedBy: reason }),
    }),
    {
      name:    'rush-order-table-session',
      storage: createJSONStorage(() => sessionStorage),
    },
  ),
)
