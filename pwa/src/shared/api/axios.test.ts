import { describe, it, expect, vi, beforeEach } from 'vitest'
import type { AxiosAdapter, InternalAxiosRequestConfig } from 'axios'
import { AxiosError } from 'axios'
import { apiClient, configureApiClient, CUSTOMER_TOKEN_HEADER } from './axios'
import { useTableSessionStore } from '@shared/store/tableSessionStore'

const { renewTableSession } = vi.hoisted(() => ({ renewTableSession: vi.fn<() => Promise<string>>() }))
vi.mock('./tableSession', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./tableSession')>()),
  renewTableSession,
}))

type Responder = (config: InternalAxiosRequestConfig) => { status: number; data?: unknown }

function respondWith(responder: Responder): InternalAxiosRequestConfig[] {
  const seen: InternalAxiosRequestConfig[] = []
  const adapter: AxiosAdapter = (config) => {
    seen.push(config)
    const { status, data = {} } = responder(config)
    const response = { status, statusText: '', headers: {}, config, data }
    return status < 400
      ? Promise.resolve(response)
      : Promise.reject(new AxiosError('failed', undefined, config, undefined, response))
  }
  apiClient.defaults.adapter = adapter
  return seen
}

const bearer = (config: InternalAxiosRequestConfig) => config.headers.get('Authorization')

describe('apiClient with a table session', () => {
  beforeEach(() => {
    renewTableSession.mockReset()
    configureApiClient({
      getToken:        () => 'customer-token',
      getRefreshToken: () => null,
      setTokens:       () => undefined,
      onAuthFailed:    () => undefined,
    })
    useTableSessionStore.setState({ qrCode: 'QR1', token: 'session-token', expiresAt: null, endedBy: null })
  })

  it('sends the table session token on order and payment routes', async () => {
    const seen = respondWith(() => ({ status: 200 }))

    await apiClient.post('/v1/orders', {})
    await apiClient.post('/v1/payments/bill/p1/cancel', {})

    expect(seen.map(bearer)).toEqual(['Bearer session-token', 'Bearer session-token'])
  })

  it('sends the signed-in customer token alongside the session so points can be redeemed', async () => {
    const seen = respondWith(() => ({ status: 200 }))

    await apiClient.post('/v1/orders', {})

    expect(seen[0]!.headers.get(CUSTOMER_TOKEN_HEADER)).toBe('customer-token')
  })

  it('keeps the customer token on every other route', async () => {
    const seen = respondWith(() => ({ status: 200 }))

    await apiClient.get('/profile/me')

    expect(bearer(seen[0]!)).toBe('Bearer customer-token')
  })

  it('renews the session once on 401 and retries with the new token', async () => {
    renewTableSession.mockImplementation(() => {
      useTableSessionStore.getState().renew('renewed-token', '2026-01-01T01:00:00Z')
      return Promise.resolve('renewed-token')
    })
    const seen = respondWith((config) =>
      bearer(config) === 'Bearer renewed-token' ? { status: 201 } : { status: 401, data: { code: 'token_expired' } })

    const response = await apiClient.post('/v1/orders', {})

    expect(response.status).toBe(201)
    expect(renewTableSession).toHaveBeenCalledTimes(1)
    expect(seen.map(bearer)).toEqual(['Bearer session-token', 'Bearer renewed-token'])
  })

  it('gives up with the original 401 when the session cannot be renewed', async () => {
    renewTableSession.mockRejectedValue(new Error('invalid QR'))
    respondWith(() => ({ status: 401, data: { code: 'qr_session_revoked' } }))

    await expect(apiClient.post('/v1/orders', {})).rejects.toMatchObject({ response: { status: 401 } })
    expect(renewTableSession).toHaveBeenCalledTimes(1)
  })
})
