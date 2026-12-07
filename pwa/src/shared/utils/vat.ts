export interface VatBreakdown {
  base:  number
  vat:   number
  total: number
}

const toCents = (amount: number): number => Math.round(amount * 100)

/**
 * Splits a VAT-inclusive amount into taxable base and VAT.
 *
 * `vatRate` is a fraction (0.10 means 10 %), the same contract the API uses.
 * The discount is taken off the inclusive total before splitting, because a
 * points discount lowers the price the customer pays, and VAT is due on that.
 *
 * The arithmetic runs in whole cents and the base is derived as total minus VAT,
 * so the two rounded lines always add up to the rounded total.
 */
export function computeVatBreakdown(
  totalInclVat: number,
  vatRate: number,
  discount = 0,
): VatBreakdown {
  if (!Number.isFinite(vatRate) || vatRate < 0 || vatRate > 1) {
    throw new RangeError(`vatRate must be a fraction between 0 and 1, received ${vatRate}`)
  }
  if (!Number.isFinite(totalInclVat) || totalInclVat < 0) {
    throw new RangeError(`totalInclVat must be a non-negative amount, received ${totalInclVat}`)
  }
  if (!Number.isFinite(discount) || discount < 0) {
    throw new RangeError(`discount must be a non-negative amount, received ${discount}`)
  }

  const totalCents = Math.max(0, toCents(totalInclVat) - toCents(discount))
  const vatCents   = Math.round((totalCents * vatRate) / (1 + vatRate))
  const baseCents  = totalCents - vatCents

  return {
    base:  baseCents / 100,
    vat:   vatCents / 100,
    total: totalCents / 100,
  }
}
