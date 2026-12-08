/**
 * The README captures, from the seeded demo tenant at 390 × 844 in a clean browser:
 *   npm run screenshots   (needs the PWA build served on BASE_URL and the API on API_BASE_URL)
 * Runs only in the "screenshots" project, never as part of the test suite.
 */
import { resolve } from 'node:path'
import { test, expect } from '../fixtures/app.fixture'
import type { Page } from '@playwright/test'
import { MenuPage } from '../pages/pwa/MenuPage'
import { TrackingPage } from '../pages/pwa/TrackingPage'
import { BillPage } from '../pages/pwa/BillPage'

const OUT = resolve(process.cwd(), '../docs/screenshots')

async function capture(page: Page, name: string): Promise<void> {
  await page.evaluate(async () => { await document.fonts.ready })
  // Toasts come and go; the capture shows the screen itself.
  await expect(page.getByRole('status').filter({ hasText: /Añadid/ })).toHaveCount(0, { timeout: 8_000 })
  await page.screenshot({ path: `${OUT}/pwa-${name}.png` })
}

test('README captures', async ({ page, api, ownTable }) => {
  test.setTimeout(120_000)
  const table = await ownTable('screenshots')
  const menu  = new MenuPage(page)

  await menu.scan(table.qrCode)
  await capture(page, 'landing')

  await page.getByRole('button', { name: 'Ver la carta y pedir' }).click()
  await menu.waitForMenuLoaded()
  await capture(page, 'menu')

  // A dish with portions and extras shows what the sheet is for.
  const croquetas = menu.dishes.filter({ hasText: 'Croquetas' }).first()
  const sheet = await menu.openDish(croquetas)
  await sheet.getByRole('radio').first().click()
  await capture(page, 'product')
  await sheet.getByRole('button', { name: /^Añadir · / }).click()
  await expect(sheet).toBeHidden()

  await menu.firstQuickDish().getByRole('button', { name: /^Añadir / }).click()
  await menu.openCart()
  await capture(page, 'cart')

  const orderId = await menu.sendOrder()
  await api.advanceOrder(orderId, 'Preparing')
  await new TrackingPage(page).waitForStatus('Preparing')
  await capture(page, 'tracking')

  await page.getByRole('button', { name: 'Pedir la cuenta' }).click()
  await new BillPage(page).waitForBill()
  await page.getByRole('radio', { name: 'A partes' }).click()
  await page.getByRole('button', { name: /^10\s%$/ }).click()
  await capture(page, 'pay')
})
