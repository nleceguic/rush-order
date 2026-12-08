import { type Page, type Locator } from '@playwright/test'

export class MenuPage {
  readonly page: Page
  readonly restaurantName: Locator
  readonly filterBar: Locator
  readonly loadingSpinner: Locator

  constructor(page: Page) {
    this.page          = page
    this.restaurantName = page.getByRole('banner').getByRole('heading', { level: 1 })
    this.filterBar      = page.getByRole('group', { name: 'Filtros' })
    this.loadingSpinner = page.locator('[class*="Spinner"], [aria-label="Cargando"]')
  }

  async goto(qrToken: string): Promise<void> {
    await this.page.goto(`/menu/${qrToken}/order`)
    // Wait for skeleton to resolve: either restaurant name appears or error state
    await this.page.waitForFunction(() => {
      const spinner = document.querySelector('[class*="animate-spin"]')
      return spinner === null
    }, { timeout: 15_000 })
  }

  async waitForMenuLoaded(): Promise<void> {
    // Every dish is an article carrying its product id — wait for at least one
    await this.page.waitForSelector('article[data-product-id]', { timeout: 15_000 })
  }

  async getCategoryList(): Promise<string[]> {
    return this.page.getByRole('navigation', { name: 'Categorías' }).getByRole('button').allTextContents()
  }

  async filterBy(filterLabel: string): Promise<void> {
    await this.filterBar.getByText(filterLabel, { exact: false }).click()
  }

  async isFilterActive(filterLabel: string): Promise<boolean> {
    const btn = this.filterBar.getByText(filterLabel, { exact: false })
    const pressed = await btn.getAttribute('aria-pressed')
    return pressed === 'true'
  }

  async getVisibleProductNames(): Promise<string[]> {
    const cards = this.page.locator('article[data-product-id] h3')
    return cards.allTextContents()
  }

  async addProductToCart(productName: string): Promise<void> {
    const addBtn = this.page.getByRole('button', {
      name: new RegExp(`Añadir ${productName}`, 'i'),
    })
    await addBtn.first().click()
  }

  /** Adds one unit of the first dish on sale; sold-out dishes have no add button. */
  async addFirstAvailableProduct(): Promise<string> {
    const card = this.page.locator('article[data-product-id]')
      .filter({ has: this.page.getByRole('button', { name: /^Añadir / }) })
      .first()
    const name = (await card.locator('h3').textContent())?.trim() ?? ''
    await card.getByRole('button', { name: /^Añadir / }).click()
    return name
  }

  async openCart(): Promise<void> {
    // The order bar appears once the cart has something in it
    await this.page.getByRole('button', { name: /^Ver pedido/ }).click()
  }

  /** Full cart flow: CartStep → GuestCount → Review → submit order. */
  async confirmOrder(): Promise<void> {
    // Step 1 — CartStep footer button
    await this.page.getByRole('button', { name: /Confirmar pedido/ }).first().click()

    // Step 2 — GuestCountStep: pick 2 comensales then continue
    await this.page.waitForSelector('text=¿Cuántos comensales?')
    await this.page.getByRole('button', { name: '2 comensales' }).click()
    await this.page.getByRole('button', { name: 'Continuar' }).click()

    // Step 3 — ReviewStep: confirm
    await this.page.waitForSelector('text=Revisa tu pedido')
    await this.page.getByRole('button', { name: /Confirmar pedido/ }).last().click()
  }

  async waitForOrderConfirmation(): Promise<void> {
    await this.page.waitForSelector('text=¡Pedido enviado!', { timeout: 20_000 })
  }

  async navigateToTracking(): Promise<void> {
    await this.page.getByRole('button', { name: 'Seguir el pedido' }).click()
  }
}
