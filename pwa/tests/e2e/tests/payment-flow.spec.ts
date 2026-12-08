/**
 * Paying the table's bill with Stripe test cards, against the real API.
 *
 * Needs the API running with Stripe test keys and Stripe's webhooks forwarded to it
 * (stripe listen --forward-to …/api/v1/payments/webhook): only the webhook marks a payment done.
 * Skipped when the API has no Stripe key, unless STRIPE_REQUIRED=1 makes that a failure.
 */
import { test, expect } from '../fixtures/app.fixture'
import { BillPage, TEST_CARDS } from '../pages/pwa/BillPage'

test.describe('Paying the bill — Stripe test cards', () => {
  // Both tests settle part of the same table's bill.
  test.describe.configure({ mode: 'serial' })

  test.beforeEach(async ({ api }) => {
    if (await api.stripeConfigured()) return
    expect(process.env.STRIPE_REQUIRED, 'STRIPE_REQUIRED is set but the API has no Stripe test key').not.toBe('1')
    test.skip(true, 'The API has no Stripe test key')
  })

  test('splits the bill equally and pays one share, leaving the rest open', async ({ page, api, ownTable }) => {
    const table   = await ownTable('payment')
    const product = await api.firstAvailableProduct(table.qrCode)
    await api.createOrder(table.id, [{ productId: product.id, quantity: 3 }])

    const bill = new BillPage(page)
    await bill.goto(table.qrCode)
    await page.getByRole('radio', { name: 'A partes' }).click()
    await bill.payByCard(TEST_CARDS.succeeds, TEST_CARDS.expiry, TEST_CARDS.cvc)

    await expect(page.getByRole('heading', { name: 'Pago completado' })).toBeVisible({ timeout: 45_000 })
    await expect(page.getByText(/^En la mesa quedan .* por pagar\.$/)).toBeVisible()
  })

  test('shows a declined card as failed and lets the guest try again', async ({ page, api, ownTable }) => {
    const table   = await ownTable('payment')
    const product = await api.firstAvailableProduct(table.qrCode)
    await api.createOrder(table.id, [{ productId: product.id, quantity: 1 }])

    const bill = new BillPage(page)
    await bill.goto(table.qrCode)
    await bill.payByCard(TEST_CARDS.declined, TEST_CARDS.expiry, TEST_CARDS.cvc)

    await expect(page.getByRole('heading', { name: 'No se ha podido cobrar' })).toBeVisible({ timeout: 45_000 })
    await page.getByRole('button', { name: 'Intentar de nuevo' }).click()
    await bill.waitForBill()
  })
})
