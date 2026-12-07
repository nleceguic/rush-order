import { useTranslation } from 'react-i18next'
import { formatCurrency, formatPercent } from '@shared/utils/format'
import { computeVatBreakdown } from '@shared/utils/vat'

interface PriceSummaryProps {
  subtotal:  number
  /** VAT as a fraction between 0 and 1, as sent by the API. */
  vatRate?:  number | undefined
  discount?: number | undefined
}

export function PriceSummary({ subtotal, vatRate, discount }: PriceSummaryProps) {
  const { t } = useTranslation()
  const hasDiscount = discount !== undefined && discount > 0
  const showVat     = vatRate !== undefined && vatRate > 0
  const { base, vat, total } = computeVatBreakdown(subtotal, vatRate ?? 0, discount ?? 0)

  return (
    <div className="space-y-1.5 text-sm">
      {hasDiscount && (
        <>
          <div className="flex justify-between text-gray-500">
            <span>{t('cart.subtotal')}</span>
            <span className="tabular-nums">{formatCurrency(subtotal)}</span>
          </div>
          <div className="flex justify-between text-green-600 font-medium">
            <span>{t('cart.pointsDiscount')}</span>
            <span className="tabular-nums">-{formatCurrency(discount)}</span>
          </div>
        </>
      )}
      {showVat ? (
        <>
          <div className="flex justify-between text-gray-500">
            <span>{t('cart.taxableBase')}</span>
            <span className="tabular-nums">{formatCurrency(base)}</span>
          </div>
          <div className="flex justify-between text-gray-500">
            <span>{t('cart.vat', { rate: formatPercent(vatRate) })}</span>
            <span className="tabular-nums">{formatCurrency(vat)}</span>
          </div>
          <div className="flex justify-between font-bold text-base text-light-text pt-2 border-t">
            <span>{t('cart.total')}</span>
            <span className="text-ember-text tabular-nums">{formatCurrency(total)}</span>
          </div>
        </>
      ) : (
        <div className="flex justify-between font-bold text-base text-light-text pt-1 border-t">
          <span>{t('cart.total')}</span>
          <span className="text-ember-text tabular-nums">{formatCurrency(total)}</span>
        </div>
      )}
    </div>
  )
}
