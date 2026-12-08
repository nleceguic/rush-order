/**
 * The guest's whole visit against the real API: scan the QR code, read the menu, open a dish,
 * fill the order, send it, follow the kitchen live and pay the table's bill with a Stripe test card.
 *
 * Needs the PWA on BASE_URL and the API on API_BASE_URL. Paying needs the API running with Stripe
 * test keys and Stripe's webhooks forwarded to it; without them the test stops before paying and
 * is reported as skipped, unless STRIPE_REQUIRED=1 makes that a failure.
 */
import { test, expect } from '../fixtures/app.fixture'
import { MenuPage } from '../pages/pwa/MenuPage'
import { TrackingPage } from '../pages/pwa/TrackingPage'
import { BillPage, TEST_CARDS } from '../pages/pwa/BillPage'

test('QR → menu → dish → cart → kitchen → live tracking → pays by card', async ({ page, api, ownTable }) => {
  const table    = await ownTable('journey')
  const menu     = new MenuPage(page)
  const tracking = new TrackingPage(page)
  const bill     = new BillPage(page)

  await test.step('scanning the QR code welcomes the guest to the restaurant and the table', async () => {
    await menu.scan(table.qrCode)
    await expect(page.getByRole('heading', { level: 1 })).toContainText('El Rincón del Chef')
    await expect(page.getByText(table.name)).toBeVisible()
    await page.getByRole('button', { name: 'Ver la carta y pedir' }).click()
    await menu.waitForMenuLoaded()
  })

  await test.step('the vegan filter narrows the menu and lifts again', async () => {
    const all = await menu.dishes.count()
    await menu.filterBy('Vegano')
    await expect(page.getByRole('button', { name: 'Vegano', exact: true })).toHaveAttribute('aria-pressed', 'true')
    await expect.poll(() => menu.dishes.count()).toBeLessThan(all)
    await menu.filterBy('Vegano')
    await expect.poll(() => menu.dishes.count()).toBe(all)
  })

  const dishName = await test.step('the dish sheet adds two of a dish', async () => {
    const dish  = menu.firstQuickDish()
    const name  = (await dish.locator('h3').textContent())?.trim() ?? ''
    const sheet = await menu.openDish(dish)
    await expect(sheet.getByRole('heading', { name })).toBeVisible()
    await sheet.getByRole('button', { name: 'Añadir una' }).click()
    await sheet.getByRole('button', { name: /^Añadir · / }).click()
    await expect(sheet).toBeHidden()
    await expect(page.getByRole('button', { name: /^Ver pedido: 2 platos/ })).toBeVisible()
    return name
  })

  await test.step('the cart lists the dish with its VAT breakdown', async () => {
    await menu.openCart()
    const lines = page.getByRole('region', { name: 'Platos del pedido' }).getByRole('listitem')
    await expect(lines).toHaveCount(1)
    await expect(lines.first()).toContainText(dishName)
    await expect(page.getByText('IVA (10 %)')).toBeVisible()
  })

  const orderId = await test.step('sending opens tracking on the new order', async () => {
    const id = await menu.sendOrder()
    await tracking.waitForStatus('Pending')
    return id
  })

  await test.step('tracking follows the kitchen live, without reloading', async () => {
    await api.advanceOrder(orderId, 'Preparing')
    await tracking.waitForStatus('Preparing')
    await api.advanceOrder(orderId, 'Ready')
    await tracking.waitForStatus('Ready')
    await expect(page.getByRole('heading', { level: 1, name: '¡Tu pedido está listo!' })).toBeVisible()
  })

  await test.step('asking for the bill shows the table total', async () => {
    await page.getByRole('button', { name: 'Pedir la cuenta' }).click()
    await bill.waitForBill()
    await expect(page.getByText(new RegExp(`^${table.name} · \\d+ rondas? · total`))).toBeVisible()
  })

  if (!(await api.stripeConfigured())) {
    expect(process.env.STRIPE_REQUIRED, 'STRIPE_REQUIRED is set but the API has no Stripe test key').not.toBe('1')
    test.skip(true, 'The API has no Stripe test key: the card payment cannot run here')
  }

  await test.step('paying by test card waits for the webhook before saying it is paid', async () => {
    await bill.payByCard(TEST_CARDS.succeeds, TEST_CARDS.expiry, TEST_CARDS.cvc)
    await expect(page.getByRole('heading', { name: 'Pago completado' })).toBeVisible({ timeout: 45_000 })
    await expect.poll(async () => (await api.order(orderId)).paidAt ?? null, { timeout: 15_000 }).not.toBeNull()
  })
})
