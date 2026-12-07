import { useTranslation } from 'react-i18next'
import { useAuthStore } from '@shared/store/authStore'
import { formatCurrency, formatNumber } from '@shared/utils/format'

const POINTS_PER_EURO = 100

interface PointsRedemptionProps {
  cartTotal:      number
  redeemedPoints: number
  onChange:       (points: number) => void
}

export function PointsRedemption({ cartTotal, redeemedPoints, onChange }: PointsRedemptionProps) {
  const { t } = useTranslation()
  const user = useAuthStore((s) => s.user)

  if (user === null || user.loyaltyPoints === 0) return null

  const maxByPolicy   = Math.floor(cartTotal * 0.20 * POINTS_PER_EURO)
  const maxRedeemable = Math.min(user.loyaltyPoints, maxByPolicy)
  const redeemEuros   = redeemedPoints / POINTS_PER_EURO

  if (maxRedeemable <= 0) return null

  return (
    <div className="rounded-2xl border border-amber-200 bg-amber-50 p-4 space-y-3">
      <div className="flex items-center justify-between">
        <div className="flex items-center gap-2">
          <span className="text-lg">⭐</span>
          <div>
            <p className="text-sm font-semibold text-light-text">
              {t('loyalty.points.available', { n: formatNumber(user.loyaltyPoints) })}
            </p>
            <p className="text-xs text-gray-500">
              {t('loyalty.points.maxRedeem', { amount: formatCurrency(maxRedeemable / POINTS_PER_EURO) })}
            </p>
          </div>
        </div>
        {redeemedPoints > 0 && (
          <span className="text-sm font-bold text-green-600">
            -{formatCurrency(redeemEuros)}
          </span>
        )}
      </div>

      <div className="space-y-1.5">
        <div className="flex justify-between text-xs text-gray-500">
          <span>{t('loyalty.points.unit', { n: formatNumber(0) })}</span>
          <span className="font-medium text-light-text">
            {redeemedPoints > 0
              ? t('loyalty.points.range', { points: formatNumber(redeemedPoints), amount: formatCurrency(redeemEuros) })
              : t('loyalty.points.none')}
          </span>
          <span>{t('loyalty.points.unit', { n: formatNumber(maxRedeemable) })}</span>
        </div>
        <input
          type="range"
          min={0}
          max={maxRedeemable}
          step={Math.max(1, Math.floor(maxRedeemable / 20))}
          value={redeemedPoints}
          onChange={(e) => onChange(parseInt(e.target.value, 10))}
          className="w-full accent-amber-500"
          aria-label={t('loyalty.points.ariaLabel')}
        />
      </div>

      {redeemedPoints === 0 && (
        <button
          type="button"
          onClick={() => onChange(maxRedeemable)}
          className="text-xs font-semibold text-amber-700 hover:text-amber-800"
        >
          {t('loyalty.points.useAll')}
        </button>
      )}
      {redeemedPoints > 0 && (
        <button
          type="button"
          onClick={() => onChange(0)}
          className="text-xs text-gray-400 hover:text-gray-600"
        >
          {t('loyalty.points.remove')}
        </button>
      )}
    </div>
  )
}
