import type { ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { PriceRow } from '@shared/components/PriceRow'
import { formatPercent } from '@shared/utils/format'
import { computeVatBreakdown } from '@shared/utils/vat'

interface PriceSummaryProps {
  subtotal:  number
  /** VAT as a fraction between 0 and 1, as sent by the API. */
  vatRate?:  number | undefined
  discount?: number | undefined
  // Goes above the figures, inside the breakdown: the points a signed-in guest can redeem.
  children?: ReactNode
}

export function PriceSummary({ subtotal, vatRate, discount, children }: PriceSummaryProps) {
  const { t } = useTranslation()
  const hasDiscount = discount !== undefined && discount > 0
  const showVat     = vatRate !== undefined && vatRate > 0
  const { base, vat, total } = computeVatBreakdown(subtotal, vatRate ?? 0, discount ?? 0)

  return (
    <section aria-label={t('cart.breakdown')} className="flex flex-col gap-2">
      {children}
      {hasDiscount && (
        <>
          <PriceRow label={t('cart.subtotal')} amount={subtotal} />
          <PriceRow label={t('cart.pointsDiscount')} amount={-discount} />
        </>
      )}
      {showVat && (
        <>
          <PriceRow label={t('cart.taxableBase')} amount={base} />
          <PriceRow label={t('cart.vat', { rate: formatPercent(vatRate) })} amount={vat} />
        </>
      )}
      <PriceRow label={t('cart.total')} amount={total} total />
    </section>
  )
}
