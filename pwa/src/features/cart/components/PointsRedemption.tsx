import { useTranslation } from 'react-i18next'
import { focusVisible } from '@shared/components/focus'
import { useAuthStore } from '@shared/store/authStore'
import { formatCurrency, formatNumber } from '@shared/utils/format'
import { maxRedeemablePoints, pointsToEuros } from '../utils/order'


interface PointsRedemptionProps {
  cartTotal:      number
  redeemedPoints: number
  onChange:       (points: number) => void
}

export function PointsRedemption({ cartTotal, redeemedPoints, onChange }: PointsRedemptionProps) {
  const { t } = useTranslation()
  const user = useAuthStore((s) => s.user)

  if (user === null || user.loyaltyPoints === 0) return null

  const maxRedeemable = maxRedeemablePoints(user.loyaltyPoints, cartTotal)
  const redeemEuros   = pointsToEuros(redeemedPoints)

  if (maxRedeemable <= 0) return null

  return (
    <div className="mb-1 flex flex-col gap-3 rounded-xl border border-light-border bg-light-surface p-4">
      <div className="flex items-center justify-between gap-3">
        <div>
          <p className="text-14 font-semibold text-light-text">
            {t('loyalty.points.available', { n: formatNumber(user.loyaltyPoints) })}
          </p>
          <p className="text-13 text-light-text-muted">
            {t('loyalty.points.maxRedeem', { amount: formatCurrency(pointsToEuros(maxRedeemable)) })}
          </p>
        </div>
        {redeemedPoints > 0 && (
          <span className="text-14 font-bold text-light-text tabular-nums">
            -{formatCurrency(redeemEuros)}
          </span>
        )}
      </div>

      <div className="flex flex-col gap-1.5">
        <div className="flex justify-between text-12 text-light-text-muted">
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
          className="h-touch w-full accent-ember"
          aria-label={t('loyalty.points.ariaLabel')}
        />
      </div>

      {redeemedPoints === 0 && (
        <button
          type="button"
          onClick={() => onChange(maxRedeemable)}
          className={`min-h-touch self-start text-14 font-semibold text-ember-text ${focusVisible}`}
        >
          {t('loyalty.points.useAll')}
        </button>
      )}
      {redeemedPoints > 0 && (
        <button
          type="button"
          onClick={() => onChange(0)}
          className={`min-h-touch self-start text-14 font-semibold text-light-text-muted ${focusVisible}`}
        >
          {t('loyalty.points.remove')}
        </button>
      )}
    </div>
  )
}
