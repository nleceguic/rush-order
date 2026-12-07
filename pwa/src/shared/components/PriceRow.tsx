import type { ReactNode } from 'react'
import { formatCurrency } from '@shared/utils/format'

interface PriceRowProps {
  label:      ReactNode
  amount:     number
  // The total closes the breakdown: bigger, bold, with a rule above.
  total?:     boolean
  className?: string
}

export function PriceRow({ label, amount, total = false, className = '' }: PriceRowProps) {
  return (
    <div
      className={[
        'flex items-baseline justify-between gap-4',
        total
          ? 'border-t border-light-border pt-2.5 text-16 font-bold text-light-text'
          : 'text-14 text-light-text-muted',
        className,
      ].join(' ')}
    >
      <span>{label}</span>
      <span className="font-mono tabular-nums">{formatCurrency(amount)}</span>
    </div>
  )
}
