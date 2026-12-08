import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import axios, { AxiosError, AxiosHeaders } from 'axios'
import { isTableSessionRequest, renewTableSession } from './tableSession'
import { useTableSessionStore } from '@shared/store/tableSessionStore'

function httpError(status: number | undefined): AxiosError {
  const response = status === undefined
    ? undefined
    : { status, statusText: '', headers: {}, config: { headers: new AxiosHeaders() }, data: {} }
  return new AxiosError('request failed', undefined, undefined, undefined, response)
}

describe('isTableSessionRequest', () => {
  it.each([
    ['/v1/orders', true],
    ['/v1/orders/123/items', true],
    ['/v1/payments/bill/123', true],
    ['/v1/tables/123/bill', true],
    ['/v1/tables/123/bill/payments', true],
    ['/v1/service-requests', true],
    ['/v1/tables/123/orders/active', true],
    ['/v1/tables/123/service-requests', true],
    ['/v1/orders/123/tracking', true],
    ['/v1/orders/123/push-subscription', true],
    ['/v1/web-push/public-key', false],
    ['/v1/tables/123/qr', false],
    ['/orders?page=1', true],
    ['/v1/qr/ABC', false],
    ['/v1/menu/public/ABC', false],
    ['/profile/orders', false],
    ['/v1/ordersx', false],
    [undefined, false],
  ])('%s → %s', (url, expected) => {
    expect(isTableSessionRequest(url)).toBe(expected)
  })
})

describe('renewTableSession', () => {
  beforeEach(() => {
    useTableSessionStore.setState({ qrCode: 'QR1', token: 'old', expiresAt: '2026-01-01T00:00:00Z', endedBy: null })
  })

  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('stores the new token when the QR code still opens a session', async () => {
    const get = vi.spyOn(axios, 'get').mockResolvedValue({
      data: { data: { sessionToken: 'new', sessionExpiresAt: '2026-01-01T01:00:00Z' } },
    })

    await expect(renewTableSession()).resolves.toBe('new')

    expect(get).toHaveBeenCalledWith(expect.stringMatching(/\/v1\/qr\/QR1$/))
    expect(useTableSessionStore.getState()).toMatchObject({ token: 'new', endedBy: null })
  })

  it('shares one request between concurrent renewals', async () => {
    const get = vi.spyOn(axios, 'get').mockResolvedValue({
      data: { data: { sessionToken: 'new', sessionExpiresAt: '2026-01-01T01:00:00Z' } },
    })

    await Promise.all([renewTableSession(), renewTableSession()])

    expect(get).toHaveBeenCalledTimes(1)
  })

  it('ends the session as an invalid QR when the code no longer exists', async () => {
    vi.spyOn(axios, 'get').mockRejectedValue(httpError(404))

    await expect(renewTableSession()).rejects.toBeDefined()

    expect(useTableSessionStore.getState()).toMatchObject({ token: null, endedBy: 'invalidQr' })
  })

  it('keeps the session when the network fails', async () => {
    vi.spyOn(axios, 'get').mockRejectedValue(httpError(undefined))

    await expect(renewTableSession()).rejects.toBeDefined()

    expect(useTableSessionStore.getState()).toMatchObject({ token: 'old', endedBy: null })
  })
})
