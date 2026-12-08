import { expect, type Page, type Locator } from '@playwright/test'

export class MenuPage {
  readonly page: Page
  readonly restaurantName: Locator
  readonly dishes: Locator

  constructor(page: Page) {
    this.page           = page
    this.restaurantName = page.getByRole('banner').getByRole('heading', { level: 1 })
    this.dishes         = page.locator('article[data-product-id]')
  }

  /** Scanning the QR code lands on the welcome screen of the table. */
  async scan(qrCode: string): Promise<void> {
    await this.page.goto(`/menu/${qrCode}`)
    await expect(this.page.getByRole('button', { name: 'Ver la carta y pedir' })).toBeVisible()
  }

  async goto(qrCode: string): Promise<void> {
    await this.page.goto(`/menu/${qrCode}/order`)
    await this.waitForMenuLoaded()
  }

  async waitForMenuLoaded(): Promise<void> {
    await expect(this.dishes.first()).toBeVisible({ timeout: 15_000 })
  }

  /** The first dish on sale that goes straight into the order, without choosing options. */
  firstQuickDish(): Locator {
    return this.dishes.filter({ has: this.page.getByRole('button', { name: /^Añadir / }) }).first()
  }

  async filterBy(label: string): Promise<void> {
    await this.page.getByRole('button', { name: label, exact: true }).click()
  }

  async openDish(dish: Locator): Promise<Locator> {
    await dish.locator('h3 button').click()
    const sheet = this.page.getByRole('dialog')
    await expect(sheet).toBeVisible()
    return sheet
  }

  async openCart(): Promise<void> {
    await this.page.getByRole('button', { name: /^Ver pedido/ }).click()
    await this.page.waitForURL(/\/menu\/[^/]+\/cart$/)
  }

  /** Sends the order from the cart screen; the guest lands on tracking. Returns the order id. */
  async sendOrder(): Promise<string> {
    await this.page.getByRole('button', { name: /^Enviar a cocina/ }).click()
    await this.page.waitForURL(/\/menu\/[^/]+\/orders\/[0-9a-f-]+$/, { timeout: 20_000 })
    return this.page.url().split('/orders/')[1] ?? ''
  }
}
