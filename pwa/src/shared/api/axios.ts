import axios, {
  type AxiosError,
  type InternalAxiosRequestConfig,
} from 'axios'
import { ENDPOINTS } from './endpoints'
import { API_BASE_URL as BASE_URL } from './baseUrl'
import { isTableSessionRequest, renewTableSession } from './tableSession'
import { useTableSessionStore } from '@shared/store/tableSessionStore'

export const CUSTOMER_TOKEN_HEADER = 'X-Customer-Token'

interface RetryConfig extends InternalAxiosRequestConfig {
  _retry?: boolean
  _retryCount?: number
}

export const apiClient = axios.create({
  baseURL: BASE_URL,
  timeout: 10_000,
  headers: { 'Content-Type': 'application/json' },
})

// These are injected once from main.tsx to avoid circular deps with stores
let _getToken:        () => string | null = () => null
let _getRefreshToken: () => string | null = () => null
let _setTokens:       (access: string, refresh: string) => void = () => undefined
let _onAuthFailed:    () => void = () => undefined

export function configureApiClient(cfg: {
  getToken:        () => string | null
  getRefreshToken: () => string | null
  setTokens:       (access: string, refresh: string) => void
  onAuthFailed:    () => void
}) {
  _getToken        = cfg.getToken
  _getRefreshToken = cfg.getRefreshToken
  _setTokens       = cfg.setTokens
  _onAuthFailed    = cfg.onAuthFailed
}

// ── Request: inject Authorization ────────────────────────────────────────────
// A guest at a table orders and pays with the table session token, which names the table.
// A signed-in customer's token then rides along in its own header so points can be redeemed.
apiClient.interceptors.request.use((config: InternalAxiosRequestConfig) => {
  const sessionToken = isTableSessionRequest(config.url)
    ? useTableSessionStore.getState().token
    : null
  const userToken = _getToken()
  if (sessionToken !== null) {
    config.headers.set('Authorization', `Bearer ${sessionToken}`)
    if (userToken !== null) config.headers.set(CUSTOMER_TOKEN_HEADER, userToken)
  } else if (userToken !== null) {
    config.headers.set('Authorization', `Bearer ${userToken}`)
  }
  return config
})

let _refreshPromise: Promise<string> | null = null

// ── Response: unwrap the backend's { status, data, message, ... } envelope ──
// (ApiResponse<T> from ApiController.OkData) so callers can type useGet<T>/
// apiClient.get<T> against the actual payload shape, not the wrapper.
/** The API wraps every answer as { status, data }; screens work with what is inside. */
export function unwrapEnvelope(body: unknown): unknown {
  if (body !== null && typeof body === 'object' && 'status' in body && 'data' in body) return body.data
  return body
}

apiClient.interceptors.response.use((res) => {
  res.data = unwrapEnvelope(res.data)
  return res
})

// ── Response: 401 refresh + 2-retry on network error ─────────────────────────
apiClient.interceptors.response.use(
  (res) => res,
  async (error: AxiosError) => {
    const config = error.config as RetryConfig | undefined
    if (config === undefined) return Promise.reject(error)

    // 401 on a table route → renew the table session once, then retry. When renewal fails the
    // session store is marked ended and the page asks the guest to scan the table again.
    if (error.response?.status === 401 && isTableSessionRequest(config.url)) {
      if (config._retry === true) return Promise.reject(error)
      config._retry = true
      try {
        // Renewal stores the new token; the request interceptor sends it on the retry.
        await renewTableSession()
        return await apiClient(config)
      } catch {
        return Promise.reject(error)
      }
    }

    // 401 → try token refresh exactly once
    if (error.response?.status === 401 && config._retry !== true) {
      config._retry = true
      try {
        if (_refreshPromise === null) {
          _refreshPromise = doRefresh()
        }
        const newToken = await _refreshPromise
        _refreshPromise = null
        config.headers.set('Authorization', `Bearer ${newToken}`)
        return await apiClient(config)
      } catch {
        _refreshPromise = null
        _onAuthFailed()
        return Promise.reject(error)
      }
    }

    // Network errors → retry up to 2 times with back-off
    const retries = config._retryCount ?? 0
    if (error.response === undefined && retries < 2) {
      config._retryCount = retries + 1
      await sleep(800 * (retries + 1))
      return apiClient(config)
    }

    return Promise.reject(error)
  },
)

async function doRefresh(): Promise<string> {
  const refreshToken = _getRefreshToken()
  if (refreshToken === null) throw new Error('No refresh token')

  // Plain axios, not apiClient: a failing refresh must not trigger another refresh.
  // That also skips the envelope unwrapping, so the tokens are read from data.data.
  const { data } = await axios.post<{ data: { accessToken: string; refreshToken: string } }>(
    `${BASE_URL}${ENDPOINTS.auth.refresh}`,
    { refreshToken },
  )
  _setTokens(data.data.accessToken, data.data.refreshToken)
  return data.data.accessToken
}

const sleep = (ms: number) => new Promise<void>((r) => setTimeout(r, ms))
