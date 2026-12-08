import { type FrameLocator, type Page } from '@playwright/test'

export class BillPage {
  readonly page: Page

  constructor(page: Page) {
    this.page = page
  }

  async goto(qrCode: string): Promise<void> {
    await this.page.goto(`/menu/${qrCode}/bill`)
    await this.page.getByRole('heading', { level: 1, name: 'La cuenta' }).waitFor()
  }

  /** Opens the card sheet and fills Stripe's Payment Element, which lives in an iframe. */
  async payByCard(number: string, expiry: string, cvc: string): Promise<void> {
    await this.page.getByRole('button', { name: 'Pagar con tarjeta' }).click()
    const stripe: FrameLocator = this.page
      .frameLocator('iframe[title*="Secure payment"], iframe[name*="__privateStripeFrame"]')
      .first()
    await stripe.locator('input[name="number"], input[autocomplete="cc-number"]').first().fill(number)
    await stripe.locator('input[name="expiry"], input[autocomplete="cc-exp"]').first().fill(expiry)
    await stripe.locator('input[name="cvc"], input[autocomplete="cc-csc"]').first().fill(cvc)
    const country = stripe.locator('select[name="country"]')
    if (await country.count() > 0) await country.selectOption('ES')
    await this.page.getByRole('dialog').getByRole('button', { name: /^Pagar / }).click()
  }
}
