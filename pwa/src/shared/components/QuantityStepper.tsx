import { Minus, Plus, X } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { focusVisible } from './focus'

interface QuantityStepperProps {
  value:          number
  onChange:       (value: number) => void
  min?:           number
  max?:           number
  // Name the dish in the labels when several steppers share a screen ("Quitar una croqueta").
  decreaseLabel?: string
  increaseLabel?: string
  // At the last unit the minus turns into a cross that takes the whole line away.
  onRemove?:      () => void
  removeLabel?:   string
  className?:     string
}

const STEP_BUTTON = [
  'inline-flex h-touch w-touch items-center justify-center rounded-md text-light-text transition-colors',
  'hover:bg-light-bg disabled:cursor-not-allowed disabled:opacity-40',
  focusVisible,
].join(' ')

export function QuantityStepper({
  value,
  onChange,
  min = 0,
  max = 99,
  decreaseLabel,
  increaseLabel,
  onRemove,
  removeLabel,
  className = '',
}: QuantityStepperProps) {
  const { t } = useTranslation()
  const removes = onRemove !== undefined && value <= Math.max(min, 1)

  return (
    <div
      className={[
        'inline-flex items-center gap-0.5 rounded-lg border border-light-border-strong bg-light-surface p-0.5',
        className,
      ].join(' ')}
    >
      <button
        type="button"
        className={STEP_BUTTON}
        aria-label={removes ? removeLabel ?? t('common.remove') : decreaseLabel ?? t('common.decrease')}
        disabled={!removes && value <= min}
        onClick={() => (removes ? onRemove() : onChange(Math.max(min, value - 1)))}
      >
        {removes ? <X size={20} aria-hidden="true" /> : <Minus size={20} aria-hidden="true" />}
      </button>
      <output aria-live="polite" className="min-w-6 text-center text-15 font-bold tabular-nums">
        {value}
      </output>
      <button
        type="button"
        className={STEP_BUTTON}
        aria-label={increaseLabel ?? t('common.increase')}
        disabled={value >= max}
        onClick={() => onChange(Math.min(max, value + 1))}
      >
        <Plus size={20} aria-hidden="true" />
      </button>
    </div>
  )
}
