import { QueryClient } from '@tanstack/react-query'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { apiClient } from '@shared/api/axios'
import { prefetchTableMenu } from './tableMenuQueries'

const QR   = { tableId: 't1', restaurantId: 'r1' }
const MENU = { categories: [] }

function early(overrides: Partial<NonNullable<Window['__earlyMenu']>> = {}) {
  window.__earlyMenu = {
    token:  'QR1',
    locale: 'es',
    qr:     Promise.resolve({ status: 'success', data: QR }),
    menu:   Promise.resolve({ status: 'success', data: MENU }),
    ...overrides,
  }
}

describe('prefetchTableMenu', () => {
  afterEach(() => {
    vi.restoreAllMocks()
    delete window.__earlyMenu
  })

  it('stores the early answers, unwrapped, under the keys the screen reads', async () => {
    const client = new QueryClient()
    early()
    prefetchTableMenu(client, 'es')
    await vi.waitFor(() => expect(client.getQueryData(['menu', 'QR1', 'es'])).toEqual(MENU))
    expect(client.getQueryData(['qr', 'QR1'])).toEqual(QR)
    expect(window.__earlyMenu).toBeUndefined()
  })

  it('leaves the menu to the screen when the app starts in another language', async () => {
    const client = new QueryClient()
    early({ locale: 'en' })
    prefetchTableMenu(client, 'es')
    await vi.waitFor(() => expect(client.getQueryData(['qr', 'QR1'])).toEqual(QR))
    expect(client.getQueryState(['menu', 'QR1', 'es'])).toBeUndefined()
    expect(client.getQueryState(['menu', 'QR1', 'en'])).toBeUndefined()
  })

  it('asks through the API client when an early request failed', async () => {
    const get = vi.spyOn(apiClient, 'get').mockResolvedValue({ data: MENU })
    const client = new QueryClient()
    const failed = Promise.reject(new Error('HTTP 503'))
    failed.catch(() => undefined)
    early({ menu: failed })
    prefetchTableMenu(client, 'es')
    await vi.waitFor(() => expect(client.getQueryData(['menu', 'QR1', 'es'])).toEqual(MENU))
    expect(get).toHaveBeenCalledWith('/v1/menu/public/QR1?locale=es')
  })

  it('does nothing outside a table link', () => {
    const client = new QueryClient()
    prefetchTableMenu(client, 'es')
    expect(client.getQueryCache().getAll()).toHaveLength(0)
  })
})
