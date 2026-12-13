/**
 * A whole visit to the deployed public demo, on a phone: scan Mesa 4, order two dishes with a
 * note, follow the kitchen live, order a second round, ask for the bill and split it between two
 * phones, each paying its share with a Stripe test card, until the table is paid.
 *
 * Runs only against the demo, with the terminal token its desktop installers carry:
 *
 *   BASE_URL=https://app.<domain> API_BASE_URL=https://api.<domain> DEMO_TERMINAL_TOKEN=… \
 *     npx playwright test --config=tests/e2e/playwright.config.ts demo-visit --workers=1
 *
 * Every run uses the same table, so the browsers must run one after the other (--workers=1).
 * The demo takes five guest orders per table every fifteen minutes and a run sends two: two
 * browsers fit in one window, a second pass needs the next one. It also takes sixty requests a
 * minute from a table, and two phones walking the whole visit in under a minute come close, so
 * a run ends by letting that minute pass before the next browser sits down. What a run leaves
 * behind (orders, payments, a free table) is what the nightly reset clears.
 */
import { test, expect, type Browser, type Page } from '@playwright/test'
import { DemoStaff } from '../helpers/DemoStaff'
import { MenuPage } from '../pages/pwa/MenuPage'
import { TrackingPage } from '../pages/pwa/TrackingPage'
import { BillPage, TEST_CARDS } from '../pages/pwa/BillPage'

const TABLE         = 'Mesa 4'
const NOTE          = 'Sin cebolla, por favor'
const SECOND_CARD   = '5555555555554444'
const terminalToken = process.env.DEMO_TERMINAL_TOKEN ?? ''
const apiBaseUrl    = process.env.API_BASE_URL ?? ''
const TABLE_MINUTE_MS = 65_000

test.skip(terminalToken === '' || apiBaseUrl === '', 'Runs only against the public demo: set DEMO_TERMINAL_TOKEN and API_BASE_URL')

/** Adds one of the nth dish on sale; a dish with options opens its sheet, where the default goes in. */
async function addDish(page: Page, menu: MenuPage, nth: number): Promise<void> {
  const add = /^Añadir /
  await menu.dishes.filter({ has: page.getByRole('button', { name: add }) }).nth(nth).getByRole('button', { name: add }).click()
  const sheet = page.getByRole('dialog')
  const opened = await sheet.waitFor({ state: 'visible', timeout: 2_000 }).then(() => true, () => false)
  if (opened) {
    await sheet.getByRole('button', { name: /^Añadir · / }).click()
    await expect(sheet).toBeHidden()
  }
}

/** Once a dish reaches the table the guest is asked to rate the visit; this one says no thanks. */
async function skipRating(page: Page): Promise<void> {
  const skip = page.getByRole('button', { name: 'Omitir' })
  await expect(skip).toBeVisible()
  await skip.click()
  await expect(skip).toBeHidden()
}

/** A second guest at the table, on a phone of the same kind as the first. */
async function secondPhone(browser: Browser, page: Page): Promise<Page> {
  const viewport = page.viewportSize() ?? { width: 390, height: 844 }
  const context = await browser.newContext({
    viewport,
    isMobile:          true,
    hasTouch:          true,
    locale:            'es-ES',
    timezoneId:        'Europe/Madrid',
    ignoreHTTPSErrors: true,
    baseURL:           test.info().project.use.baseURL,
  })
  return context.newPage()
}

test('Mesa 4: two rounds, live tracking and a bill split between two cards', async ({ page, browser, request }) => {
  test.setTimeout(240_000 + TABLE_MINUTE_MS)
  const staff    = new DemoStaff(request, apiBaseUrl, terminalToken)
  const menu     = new MenuPage(page)
  const tracking = new TrackingPage(page)
  const bill     = new BillPage(page)

  const table = await test.step('the table is ready for a new guest', async () => {
    const t = await staff.table(TABLE)
    await staff.makeReady(t)
    return t
  })

  await test.step('scanning the QR code opens the table', async () => {
    await menu.scan(table.qrCode)
    await expect(page.getByText(TABLE)).toBeVisible()
    await page.getByRole('button', { name: 'Ver la carta y pedir' }).click()
    await menu.waitForMenuLoaded()
  })

  const firstOrder = await test.step('two dishes with a note go to the kitchen', async () => {
    await addDish(page, menu, 0)
    await addDish(page, menu, 1)
    await expect(page.getByRole('button', { name: /^Ver pedido: 2 platos/ })).toBeVisible()

    await menu.openCart()
    await expect(page.getByRole('region', { name: 'Platos del pedido' }).getByRole('listitem')).toHaveCount(2)
    await page.getByLabel('Nota para todo el pedido').fill(NOTE)
    const id = await menu.sendOrder()
    await tracking.waitForStatus('Pending')
    expect((await staff.order(id)).notes).toBe(NOTE)
    return id
  })

  await test.step('the kitchen moves the order and the phone follows without reloading', async () => {
    await staff.advanceOrder(firstOrder, 'Preparing')
    await tracking.waitForStatus('Preparing')
    await staff.advanceOrder(firstOrder, 'Ready')
    await tracking.waitForStatus('Ready')
    await expect(page.getByRole('heading', { level: 1, name: '¡Tu pedido está listo!' })).toBeVisible()
    await staff.advanceOrder(firstOrder, 'Served')
    await tracking.waitForStatus('Served')
    await skipRating(page)
  })

  const secondOrder = await test.step('a second round joins the same bill', async () => {
    await page.getByRole('link', { name: 'Pedir otra ronda' }).click()
    await menu.waitForMenuLoaded()
    await addDish(page, menu, 2)
    await menu.openCart()
    await expect(page.getByRole('heading', { level: 1, name: 'Nueva ronda' })).toBeVisible()
    const id = await menu.sendOrder()
    expect(id).not.toBe(firstOrder)
    await tracking.waitForStatus('Pending')
    await staff.advanceOrder(id, 'Served')
    await tracking.waitForStatus('Served')
    await skipRating(page)
    return id
  })

  await test.step('asking for the bill shows every round', async () => {
    await page.getByRole('button', { name: 'Pedir la cuenta' }).click()
    await bill.waitForBill()
    await expect.poll(() => staff.billRequested(table.id)).toBe(true)
    const { rounds } = await staff.bill(table.id)
    expect(rounds).toBeGreaterThanOrEqual(2)
    await expect(page.getByText(new RegExp(`^${TABLE} · ${rounds} rondas · total`))).toBeVisible()
  })

  await test.step('the first guest pays half', async () => {
    await page.getByRole('radio', { name: 'A partes' }).click()
    await expect(page.getByText('Tu parte (1 de 2)')).toBeVisible()
    await bill.payByCard(TEST_CARDS.succeeds, TEST_CARDS.expiry, TEST_CARDS.cvc)
    await expect(page.getByRole('heading', { name: 'Pago completado' })).toBeVisible({ timeout: 60_000 })
    await expect(page.getByText(/^En la mesa quedan .* por pagar\.$/)).toBeVisible()
  })

  await test.step('the second guest, on another phone, pays the other half', async () => {
    const other = await secondPhone(browser, page)
    try {
      const otherBill = new BillPage(other)
      await new MenuPage(other).scan(table.qrCode)
      await other.getByRole('button', { name: 'Ver la cuenta de la mesa' }).click()
      await otherBill.waitForBill()
      await expect(other.getByText('Tu parte (2 de 2)')).toBeVisible()
      await otherBill.payByCard(SECOND_CARD, TEST_CARDS.expiry, TEST_CARDS.cvc)
      await expect(other.getByRole('heading', { name: 'Pago completado' })).toBeVisible({ timeout: 60_000 })
      await expect(other.getByText('La cuenta de la mesa está pagada. ¡Gracias!')).toBeVisible()
    } finally {
      await other.context().close()
    }
  })

  await test.step('the table is paid and waits for cleaning', async () => {
    for (const id of [firstOrder, secondOrder]) {
      expect((await staff.order(id)).status).toBe('Paid')
    }
    const after = await staff.bill(table.id)
    expect(after.rounds).toBe(0)
    expect((await staff.table(TABLE)).status).toBe('Cleaning')
  })

  await test.step('the staff clear the table for the next visitor', async () => {
    await staff.makeReady(await staff.table(TABLE))
    expect((await staff.table(TABLE)).status).toBe('Free')
  })

  await test.step("the table's minute of requests runs out", async () => {
    await new Promise((resolve) => setTimeout(resolve, TABLE_MINUTE_MS))
  })
})
