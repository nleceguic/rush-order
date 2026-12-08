/**
 * API health (read-only, safe against any environment, used by the post-deploy smoke gate).
 */
import { test, expect, DEMO_QR } from '../fixtures/app.fixture'

test.describe('API health @critical', () => {
  test('health endpoint returns 200', async ({ request, api }) => {
    const response = await request.get(`${api.baseUrl}/health`)
    expect(response.status()).toBe(200)
  })

  test('the demo table resolves and its menu loads', async ({ request, api }) => {
    expect((await request.get(`${api.baseUrl}/api/v1/qr/${DEMO_QR}`)).status()).toBe(200)
    expect((await request.get(`${api.baseUrl}/api/v1/menu/public/${DEMO_QR}?locale=es`)).status()).toBe(200)
  })
})
