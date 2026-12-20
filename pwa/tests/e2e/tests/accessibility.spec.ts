/**
 * Accessibility of every guest screen in a real browser: axe on each state the guest can reach,
 * the whole order placed with the keyboard alone, what a screen reader is told about prices and
 * order states, and reduced motion. Contrast is part of the axe run (WCAG 2.2 AA).
 */
import AxeBuilder from '@axe-core/playwright'
import { test, expect, DEMO_QR } from '../fixtures/app.fixture'
import type { Locator, Page } from '@playwright/test'
import { MenuPage } from '../pages/pwa/MenuPage'
import { TrackingPage } from '../pages/pwa/TrackingPage'
import { BillPage } from '../pages/pwa/BillPage'

const WCAG = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']

/** Fails on serious and critical violations; lesser ones are attached to the report. */
async function expectNoSeriousViolations(page: Page, screen: string): Promise<void> {
  // Stripe's card fields live in its own iframes, outside what this app can change.
  const { violations } = await new AxeBuilder({ page }).withTags(WCAG).exclude('iframe[name^="__privateStripe"]').analyze()
  const serious = violations.filter((v) => v.impact === 'serious' || v.impact === 'critical')
  const minor   = violations.filter((v) => !serious.includes(v))
  if (minor.length > 0) {
    test.info().annotations.push({
      type:        'axe (minor)',
      description: `${screen}: ${minor.map((v) => `${v.id} ×${v.nodes.length}`).join(', ')}`,
    })
  }
  expect(
    serious.map((v) => `${v.impact} ${v.id}: ${v.nodes.map((n) => n.target.join(' ')).join(' | ')}`),
    `serious accessibility violations on ${screen}`,
  ).toEqual([])
}

/** Presses Tab until the target has focus, as a keyboard user would. */
async function tabTo(page: Page, target: Locator, maxPresses = 80): Promise<void> {
  for (let i = 0; i < maxPresses; i++) {
    if (await target.evaluate((el) => el === document.activeElement)) return
    await page.keyboard.press('Tab')
  }
  throw new Error(`Tab never reached ${target.toString()}`)
}

test.describe('axe finds no serious violations', () => {
  test('the pages the staff reach from an email', async ({ page }) => {
    await page.goto('/staff')
    await expect(page.getByRole('link', { name: 'Descargar para Windows' })).toBeVisible()
    await expectNoSeriousViolations(page, 'staff')

    await page.goto('/reset-password?token=not-a-token')
    await page.getByRole('button', { name: 'Guardar contraseña' }).click()
    await expect(page.getByRole('alert')).toBeVisible()
    await expectNoSeriousViolations(page, 'reset password, too short')

    await page.getByLabel('Contraseña nueva').fill('nueva-clave')
    await page.getByLabel('Repite la contraseña').fill('nueva-clave')
    await page.getByRole('button', { name: 'Guardar contraseña' }).click()
    await expect(page.getByRole('alert')).toContainText('ha caducado')
    await expectNoSeriousViolations(page, 'reset password, expired link')
  })

  test('welcome, menu, dish sheet, filters and search @critical', async ({ page }) => {
    const menu = new MenuPage(page)
    await menu.scan(DEMO_QR)
    await expectNoSeriousViolations(page, 'welcome')

    await menu.goto(DEMO_QR)
    await expectNoSeriousViolations(page, 'menu')

    await menu.openDish(menu.firstQuickDish())
    await expectNoSeriousViolations(page, 'dish sheet')
    await page.keyboard.press('Escape')

    await page.getByRole('button', { name: /^Ocultar alérgenos/ }).click()
    await expect(page.getByRole('dialog')).toBeVisible()
    await expectNoSeriousViolations(page, 'allergen filter')
    await page.keyboard.press('Escape')

    await page.getByRole('button', { name: 'Buscar' }).click()
    await page.getByRole('searchbox').fill('zzzz')
    await expect(page.getByRole('status').filter({ hasText: /zzzz/ })).toBeVisible()
    await expectNoSeriousViolations(page, 'search without results')
  })

  test('empty cart, full cart, tracking and the bill', async ({ page, api, ownTable }) => {
    const table = await ownTable('screens')
    const menu  = new MenuPage(page)

    await page.goto(`/menu/${table.qrCode}/cart`)
    await expect(page.getByText('Tu pedido está vacío')).toBeVisible()
    await expectNoSeriousViolations(page, 'empty cart')

    await menu.goto(table.qrCode)
    await menu.firstQuickDish().getByRole('button', { name: /^Añadir / }).click()
    await menu.openCart()
    await expectNoSeriousViolations(page, 'cart')

    const orderId = await menu.sendOrder()
    await new TrackingPage(page).waitForStatus('Pending')
    await expectNoSeriousViolations(page, 'tracking, received')
    await api.advanceOrder(orderId, 'Served')
    await expect(page.getByRole('heading', { level: 1, name: 'Ya está en tu mesa' })).toBeVisible()
    await expectNoSeriousViolations(page, 'tracking, served with the rating sheet')

    await new BillPage(page).goto(table.qrCode)
    await expectNoSeriousViolations(page, 'bill, whole')
    await page.getByRole('radio', { name: 'A partes' }).click()
    await expectNoSeriousViolations(page, 'bill, equal shares')
    await page.getByRole('radio', { name: 'Por platos' }).click()
    await expectNoSeriousViolations(page, 'bill, by dish')
  })

  test.describe(() => {
    // Requests the service worker makes are out of reach of page.route, which fakes the failure.
    test.use({ serviceWorkers: 'block' })
    test('error and edge screens', async ({ page, context }) => {
      await page.goto('/menu/NOT-A-TABLE/order')
      await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
      await expectNoSeriousViolations(page, 'invalid QR code')

      await page.route('**/api/v1/qr/**', (route) => route.abort('failed'))
      await page.goto(`/menu/${DEMO_QR}`)
      await expect(page.getByRole('button', { name: 'Intentar de nuevo' })).toBeVisible()
      await expectNoSeriousViolations(page, 'connection error')
      await page.unroute('**/api/v1/qr/**')

      await new MenuPage(page).goto(DEMO_QR)
      await context.setOffline(true)
      await expect(page.getByText(/^Sin conexión\./)).toBeVisible()
      await expectNoSeriousViolations(page, 'menu offline')
      await context.setOffline(false)

      await page.goto('/profile')
      await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
      await expectNoSeriousViolations(page, 'profile')
    })
  })
})

test('the whole order can be placed with the keyboard alone', async ({ page, ownTable }) => {
  const table = await ownTable('keyboard')
  await page.goto(`/menu/${table.qrCode}`)

  await tabTo(page, page.getByRole('button', { name: 'Ver la carta y pedir' }))
  await page.keyboard.press('Enter')
  const menu = new MenuPage(page)
  await menu.waitForMenuLoaded()

  // The dish sheet opens from the dish name, keeps focus inside and gives it back on Escape.
  const dish   = menu.firstQuickDish()
  const opener = dish.locator('h3 button')
  await tabTo(page, opener)
  await page.keyboard.press('Enter')
  const sheet = page.getByRole('dialog')
  await expect(sheet).toBeVisible()
  for (let i = 0; i < 15; i++) {
    await page.keyboard.press('Tab')
    expect(await sheet.evaluate((el) => el.contains(document.activeElement))).toBe(true)
  }
  await page.keyboard.press('Escape')
  await expect(sheet).toBeHidden()
  await expect(opener).toBeFocused()

  await tabTo(page, dish.getByRole('button', { name: /^Añadir / }))
  await page.keyboard.press('Enter')
  await tabTo(page, page.getByRole('button', { name: /^Ver pedido/ }))
  await page.keyboard.press('Enter')
  await page.waitForURL(/\/cart$/)

  await tabTo(page, page.getByRole('button', { name: /^Enviar a cocina/ }))
  await page.keyboard.press('Enter')
  await page.waitForURL(/\/orders\/[0-9a-f-]+$/)

  await tabTo(page, page.getByRole('button', { name: 'Pedir la cuenta' }))
  await page.keyboard.press('Enter')
  await new BillPage(page).waitForBill()
  // A radio group is one tab stop; the arrows move the choice within it.
  await tabTo(page, page.getByRole('radio', { name: 'Todo' }))
  await page.keyboard.press('ArrowRight')
  await expect(page.getByRole('radio', { name: 'A partes' })).toBeChecked()
  await expect(page.getByRole('radio', { name: 'A partes' })).toBeFocused()
})

test.describe('what a screen reader is told', () => {
  test('dishes and the order bar carry their prices', async ({ page }) => {
    const menu = new MenuPage(page)
    await menu.goto(DEMO_QR)
    const dish  = menu.firstQuickDish()
    const name  = (await dish.locator('h3').textContent())?.trim() ?? ''
    await expect(dish).toContainText(/\d+,\d{2}\s€/)
    await dish.getByRole('button', { name: `Añadir ${name}` }).click()
    await expect(page.getByRole('button', { name: /^Ver pedido: 1 plato, \d+,\d{2}\s€$/ })).toBeVisible()
  })

  test('tracking announces each kitchen step in a live region', async ({ page, api, ownTable }) => {
    const table = await ownTable('screenReader')
    const menu  = new MenuPage(page)
    await menu.goto(table.qrCode)
    await menu.firstQuickDish().getByRole('button', { name: /^Añadir / }).click()
    await menu.openCart()
    await expect(page.getByRole('button', { name: /^Enviar a cocina · \d+,\d{2}\s€$/ })).toBeVisible()
    const orderId = await menu.sendOrder()

    const live = page.locator('[aria-live="polite"][aria-atomic="true"]').filter({ has: page.getByRole('heading', { level: 1 }) })
    await expect(live).toContainText('Recibido')
    await api.advanceOrder(orderId, 'Preparing')
    await expect(live).toContainText('En cocina')
    await expect(page.locator('ol [aria-current="step"]')).toContainText('En cocina')

    await page.getByRole('button', { name: 'Pedir la cuenta' }).click()
    const breakdown = page.locator('dl[aria-live="polite"]')
    await expect(breakdown).toContainText(/\d+,\d{2}\s€/)
  })
})

test('reduced motion turns animations and smooth scrolling off', async ({ page }) => {
  await page.emulateMedia({ reducedMotion: 'reduce' })
  const menu = new MenuPage(page)
  await menu.goto(DEMO_QR)
  await menu.openDish(menu.firstQuickDish())

  const timings = await page.getByRole('dialog').evaluate((el) => {
    const style = getComputedStyle(el)
    return [style.animationDuration, style.transitionDuration].flatMap((v) => v.split(',')).map((v) => parseFloat(v))
  })
  for (const seconds of timings) expect(seconds).toBeLessThanOrEqual(0.0001)
  expect(await page.evaluate(() => getComputedStyle(document.documentElement).scrollBehavior)).toBe('auto')
})
