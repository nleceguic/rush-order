import { type Page } from '@playwright/test'

/** The step each order status shows on the tracking screen. */
const STEP_LABELS: Record<string, string> = {
  Pending:   'Recibido',
  Confirmed: 'Recibido',
  Preparing: 'En cocina',
  Ready:     'Listo para servir',
  Served:    'En tu mesa',
}

export class TrackingPage {
  readonly page: Page

  constructor(page: Page) {
    this.page = page
  }

  /** Needs the table session of the tab: /tracking/:id forwards to the table's tracking route. */
  async goto(orderId: string): Promise<void> {
    await this.page.goto(`/tracking/${orderId}`)
    await this.page.waitForURL(/\/menu\/[^/]+\/orders\//)
  }

  /** The label of the step the order is on, from the list of steps. */
  async getCurrentStatus(): Promise<string> {
    const text = await this.page.locator('ol [aria-current="step"]').first().textContent()
    return text?.split(',')[0]?.trim() ?? ''
  }

  /** Waits until the order is on the step of the given status (or a step label itself). */
  async waitForStatus(status: string, timeout = 20_000): Promise<void> {
    const label = STEP_LABELS[status] ?? status
    await this.page
      .locator('ol [aria-current="step"]', { hasText: label })
      .waitFor({ state: 'visible', timeout })
  }

  async isReady(): Promise<boolean> {
    return this.page.getByRole('heading', { level: 1, name: '¡Tu pedido está listo!' }).isVisible()
  }

  async getHeadline(): Promise<string> {
    return (await this.page.getByRole('heading', { level: 1 }).textContent())?.trim() ?? ''
  }
}
