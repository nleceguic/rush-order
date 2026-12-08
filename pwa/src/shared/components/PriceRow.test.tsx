import { describe, expect, it } from 'vitest'
import { render, screen } from '@testing-library/react'
import i18n from '@app/i18n'
import { PriceRow } from './PriceRow'

describe('PriceRow', () => {
  it('shows the label and the amount in the guest’s locale with tabular figures', () => {
    render(<PriceRow label="Base imponible" amount={47.73} />)
    expect(screen.getByText('Base imponible')).toBeInTheDocument()
    const amount = screen.getByText(/47,73\s€/)
    // The customer app sets prices in Inter, as its mockups do; only the figures are tabular.
    expect(amount).toHaveClass('tabular-nums')
    expect(amount).not.toHaveClass('font-mono')
  })

  it('follows a language change', async () => {
    await i18n.changeLanguage('en')
    render(<PriceRow label="Total" amount={52.5} total />)
    expect(screen.getByText('€52.50')).toBeInTheDocument()
  })

  it('sets the total apart', () => {
    render(<PriceRow label="Total" amount={52.5} total />)
    expect(screen.getByText('Total').parentElement).toHaveClass('font-bold', 'border-t')
  })
})
