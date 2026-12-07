import { describe, expect, it } from 'vitest'
import { computeVatBreakdown } from './vat'

const cents = (amount: number) => Math.round(amount * 100)

function expectLinesAddUp(base: number, vat: number, total: number) {
  expect(cents(base) + cents(vat)).toBe(cents(total))
}

describe('computeVatBreakdown', () => {
  it.each([
    // total, rate, base, vat
    [21.0,  0.10, 19.09, 1.91],
    [8.5,   0.10, 7.73,  0.77],
    [34.5,  0.10, 31.36, 3.14],
    [0.01,  0.10, 0.01,  0],
    [21.0,  0.21, 17.36, 3.64],
    [8.5,   0.21, 7.02,  1.48],
    [34.5,  0.21, 28.51, 5.99],
    [0.01,  0.21, 0.01,  0],
  ])('splits %s € at rate %s into %s € base and %s € VAT', (total, rate, base, vat) => {
    const result = computeVatBreakdown(total, rate)

    expect(result).toEqual({ base, vat, total })
    expectLinesAddUp(result.base, result.vat, result.total)
  })

  it.each([21.0, 8.5, 34.5, 0.01])('leaves %s € untouched at rate 0', (total) => {
    expect(computeVatBreakdown(total, 0)).toEqual({ base: total, vat: 0, total })
  })

  it('treats the rate as a fraction, not a percentage', () => {
    expect(() => computeVatBreakdown(8.5, 10)).toThrow(RangeError)
  })

  it('rejects negative or non-finite input', () => {
    expect(() => computeVatBreakdown(8.5, -0.1)).toThrow(RangeError)
    expect(() => computeVatBreakdown(8.5, Number.NaN)).toThrow(RangeError)
    expect(() => computeVatBreakdown(-1, 0.1)).toThrow(RangeError)
    expect(() => computeVatBreakdown(8.5, 0.1, -1)).toThrow(RangeError)
  })

  describe('with a points discount', () => {
    it('applies VAT to the discounted total', () => {
      const result = computeVatBreakdown(21.0, 0.10, 2.0)

      expect(result).toEqual({ base: 17.27, vat: 1.73, total: 19.0 })
      expectLinesAddUp(result.base, result.vat, result.total)
    })

    it('avoids floating point drift when subtracting the discount', () => {
      // 12.3 - 0.1 evaluates to 12.200000000000001 in floating point.
      const result = computeVatBreakdown(12.3, 0.21, 0.1)

      expect(result).toEqual({ base: 10.08, vat: 2.12, total: 12.2 })
      expectLinesAddUp(result.base, result.vat, result.total)
    })

    it('never produces a negative total when the discount exceeds the order', () => {
      expect(computeVatBreakdown(5.0, 0.10, 8.0)).toEqual({ base: 0, vat: 0, total: 0 })
    })
  })

  it('keeps base and VAT consistent with the total for every cent up to 100 €', () => {
    for (const rate of [0.04, 0.10, 0.21]) {
      for (let c = 0; c <= 10_000; c++) {
        const { base, vat, total } = computeVatBreakdown(c / 100, rate)
        expect(cents(total)).toBe(c)
        expectLinesAddUp(base, vat, total)
      }
    }
  })
})
