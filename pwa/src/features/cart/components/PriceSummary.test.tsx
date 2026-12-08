import { act, render, screen } from '@testing-library/react'
import i18n from 'i18next'
import { describe, expect, it } from 'vitest'
import { PriceSummary } from './PriceSummary'

function rowText(label: string | RegExp) {
  // Intl puts non-breaking spaces before the euro and percent signs; \s matches them.
  return screen.getByText(label).parentElement?.textContent?.replace(/\s/g, ' ')
}

describe('PriceSummary', () => {
  it('splits a 21,00 € order at 10 % into base and VAT', () => {
    render(<PriceSummary subtotal={21} vatRate={0.1} />)

    expect(rowText('Base imponible')).toBe('Base imponible19,09 €')
    expect(rowText(/^IVA /)).toBe('IVA (10 %)1,91 €')
    expect(rowText('Total')).toBe('Total21,00 €')
  })

  it('applies VAT after the points discount', () => {
    render(<PriceSummary subtotal={21} vatRate={0.1} discount={2} />)

    expect(rowText('Descuento con puntos')).toBe('Descuento con puntos-2,00 €')
    expect(rowText('Base imponible')).toBe('Base imponible17,27 €')
    expect(rowText(/^IVA /)).toBe('IVA (10 %)1,73 €')
    expect(rowText('Total')).toBe('Total19,00 €')
  })

  it('shows only the total when the restaurant has no VAT rate', () => {
    render(<PriceSummary subtotal={8.5} />)

    expect(screen.queryByText('Base imponible')).not.toBeInTheDocument()
    expect(rowText('Total')).toBe('Total8,50 €')
  })

  it('follows the language chosen in the app, not the browser', async () => {
    render(<PriceSummary subtotal={21} vatRate={0.1} />)

    await act(() => i18n.changeLanguage('en'))

    expect(rowText('Tax base')).toBe('Tax base€19.09')
    expect(rowText(/^VAT /)).toBe('VAT (10%)€1.91')
    expect(rowText('Total')).toBe('Total€21.00')
  })
})
