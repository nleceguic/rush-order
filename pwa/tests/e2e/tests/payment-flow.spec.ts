/**
 * E2E — paying the table's bill with Stripe test cards.
 *
 * Requires the PWA and the API running against Stripe in test mode, with Stripe's webhooks
 * forwarded to the API (stripe listen --forward-to …/api/v1/payments/webhook): only the webhook
 * marks a payment as done. Skips itself when the API is down or card payments are not set up.
 */
import { test, expect, OWNER_EMAIL, DEMO_PASSWORD } from '../fixtures/app.fixture'
import type { Page } from '@playwright/test'
import { BillPage } from '../pages/pwa/BillPage'
import { RestaurantApiHelper } from '../helpers/RestaurantApiHelper'

const SUCCEEDS = '4242424242424242'
const DECLINED = '4000000000000002'
const EXPIRY   = '12/34'
const CVC      = '123'

test.describe('Paying the bill — Stripe test cards', () => {
  let qrCode: string

  test.beforeEach(async ({ request }) => {
    const api = new RestaurantApiHelper(request)
    if (!(await api.isHealthy())) test.skip(true, 'API server is not reachable')

    const token        = await api.login(OWNER_EMAIL, DEMO_PASSWORD)
    const restaurantId = await api.getRestaurantId(token)
    const table        = await api.getFirstTable(token, restaurantId)
    const product      = await api.getFirstAvailableProduct(restaurantId)
    await api.createOrder(token, table.id, [{ productId: product.id, quantity: 2 }])
    qrCode = table.qrCode
  })

  async function openBill(page: Page): Promise<BillPage> {
    const bill = new BillPage(page)
    await bill.goto(qrCode)
    if (await page.getByText('El pago con tarjeta no está disponible').isVisible({ timeout: 5_000 }).catch(() => false)) {
      test.skip(true, 'Stripe is not configured in this environment')
    }
    return bill
  }

  test('pays the whole bill by card and waits for the webhook before saying so', async ({ page }) => {
    const bill = await openBill(page)

    await bill.payByCard(SUCCEEDS, EXPIRY, CVC)

    await expect(page.getByRole('heading', { name: 'Pago completado' })).toBeVisible({ timeout: 45_000 })
    await expect(page.getByText('La cuenta de la mesa está pagada. ¡Gracias!')).toBeVisible()
  })

  test('shows a declined card as failed and lets the guest try again', async ({ page }) => {
    const bill = await openBill(page)

    await bill.payByCard(DECLINED, EXPIRY, CVC)

    await expect(page.getByRole('heading', { name: 'No se ha podido cobrar' })).toBeVisible({ timeout: 45_000 })
    await page.getByRole('button', { name: 'Intentar de nuevo' }).click()
    await expect(page.getByRole('heading', { level: 1, name: 'La cuenta' })).toBeVisible()
  })
})
