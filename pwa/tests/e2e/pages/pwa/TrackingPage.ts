import { expect, type Page } from '@playwright/test'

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

  /** Waits until the order is on the step of the given status. */
  async waitForStatus(status: keyof typeof STEP_LABELS, timeout = 10_000): Promise<void> {
    await expect(this.page.locator('ol [aria-current="step"]', { hasText: STEP_LABELS[status] }))
      .toBeVisible({ timeout })
  }
}
