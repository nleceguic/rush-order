import axios from 'axios'
import { API_BASE_URL } from './baseUrl'
import { useTableSessionStore } from '@shared/store/tableSessionStore'

interface QrSessionResponse {
  data: {
    sessionToken:     string
    sessionExpiresAt: string
  }
}

// Order, payment and service request routes, and the table's open orders, requests and bill,
// accept the table session token instead of a customer account.
const TABLE_SESSION_ROUTE = /^\/(v1\/)?(orders|payments|service-requests|tables\/[^/?]+\/(orders|service-requests|bill))(\/|\?|$)/

export function isTableSessionRequest(url: string | undefined): boolean {
  return url !== undefined && TABLE_SESSION_ROUTE.test(url)
}

let renewing: Promise<string> | null = null

/**
 * Asks for a new table session with the QR code this tab was opened with. Scanning the sticker
 * again leads to the same code, so this is what a re-scan would do, minus the camera. It only
 * fails for good when the code no longer opens a session (regenerated, or the table is gone);
 * then the session is marked ended and the guest is asked to scan the table's current code.
 */
export function renewTableSession(): Promise<string> {
  renewing ??= doRenew().finally(() => {
    renewing = null
  })
  return renewing
}

async function doRenew(): Promise<string> {
  const { qrCode, renew, end } = useTableSessionStore.getState()
  if (qrCode === null) {
    end('expired')
    throw new Error('There is no table session to renew.')
  }

  try {
    const { data } = await axios.get<QrSessionResponse>(
      `${API_BASE_URL}/v1/qr/${encodeURIComponent(qrCode)}`,
    )
    renew(data.data.sessionToken, data.data.sessionExpiresAt)
    return data.data.sessionToken
  } catch (error) {
    // Without a response the network failed: the session may still be fine, so keep it and
    // let the caller show its own retry.
    if (axios.isAxiosError(error) && error.response !== undefined) {
      end(error.response.status === 404 ? 'invalidQr' : 'expired')
    }
    throw error
  }
}
