import { describe, expect, it } from 'vitest'
import i18n from '@app/i18n'
import { formatCurrency, formatPercent } from './format'

// Intl puts a no-break space or a narrow one between the figure and the sign.
const plain = (text: string) => text.replace(/[\u00a0\u202f]/g, ' ')

describe('formatCurrency', () => {
  it('writes euros the Spanish way, with a comma and the sign after', () => {
    expect(plain(formatCurrency(21))).toBe('21,00 €')
    expect(plain(formatCurrency(3.5))).toBe('3,50 €')
    expect(plain(formatCurrency(1234.5))).toBe('1234,50 €')
  })

  it('rounds to the cent', () => {
    expect(plain(formatCurrency(19.0909))).toBe('19,09 €')
    expect(plain(formatCurrency(0.005))).toBe('0,01 €')
  })

  it('follows the language the guest picked', async () => {
    await i18n.changeLanguage('en')
    expect(plain(formatCurrency(1234.5))).toBe('€1,234.50')
    await i18n.changeLanguage('fr')
    expect(plain(formatCurrency(3.5))).toBe('3,50 €')
    await i18n.changeLanguage('ca')
    expect(plain(formatCurrency(3.5))).toBe('3,50 €')
  })
})

describe('formatPercent', () => {
  it('shows a VAT rate stored as a fraction', () => {
    expect(plain(formatPercent(0.1))).toBe('10 %')
    expect(plain(formatPercent(0.21))).toBe('21 %')
  })
})
