/**
 * Without a network: the menu the guest already opened still reads, sending says why it did not
 * go out, and the order is never lost. Needs a production build (the service worker does not run
 * under the Vite dev server).
 */
import { test, expect } from '../fixtures/app.fixture'
import { MenuPage } from '../pages/pwa/MenuPage'

test('the visited menu reads offline, sending explains why it failed and the cart survives', async ({
  page, context, ownTable,
}) => {
  const table = await ownTable('offline')
  const menu  = new MenuPage(page)

  await test.step('first visit, online: the service worker takes over and keeps the menu', async () => {
    await menu.goto(table.qrCode)
    await page.evaluate(async () => { await navigator.serviceWorker.ready })
    await page.reload()
    await menu.waitForMenuLoaded()
    expect(await page.evaluate(() => navigator.serviceWorker.controller !== null)).toBe(true)
  })

  const dish = menu.firstQuickDish()
  const name = (await dish.locator('h3').textContent())?.trim() ?? ''
  await dish.getByRole('button', { name: /^Añadir / }).click()

  await test.step('offline, a reload still opens the menu and says there is no connection', async () => {
    await context.setOffline(true)
    await page.reload()
    await menu.waitForMenuLoaded()
    await expect(page.getByRole('status').filter({ hasText: /^Sin conexión\./ })).toBeVisible()
    await expect(page.getByRole('button', { name: /^Ver pedido: 1 plato/ })).toBeVisible()
  })

  await test.step('sending offline keeps the order and says it has not gone out', async () => {
    await menu.openCart()
    await page.getByRole('button', { name: /^Enviar a cocina/ }).click()
    await expect(page.getByRole('alert')).toHaveText(/No hay conexión y el pedido no ha salido/)
    await expect(page).toHaveURL(/\/cart$/)
    await page.reload()
    await expect(page.getByRole('region', { name: 'Platos del pedido' })).toContainText(name)
  })

  await test.step('back online, the same order goes out', async () => {
    await context.setOffline(false)
    await expect(page.getByRole('status').filter({ hasText: /^Sin conexión\./ })).toBeHidden()
    await menu.sendOrder()
  })
})
