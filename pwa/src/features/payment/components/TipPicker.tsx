import { useId, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { focusVisible } from '@shared/components/focus'
import { formatPercent } from '@shared/utils/format'
import { parseTip, type TipChoice } from '../utils/split'

interface TipPickerProps {
  choice:   TipChoice
  onChange: (choice: TipChoice) => void
}

type Option = 'none' | 5 | 10 | 'custom'

const OPTIONS: readonly Option[] = ['none', 5, 10, 'custom']

function selected(choice: TipChoice): Option {
  if (choice.kind === 'percent') return choice.percent
  return choice.kind
}

/** Tip for the team, charged with the guest's part but kept apart from the bill. */
export function TipPicker({ choice, onChange }: TipPickerProps) {
  const { t } = useTranslation()
  const inputId = useId()
  const errorId = useId()
  const [typed, setTyped] = useState(choice.kind === 'custom' ? String(choice.amount) : '')
  const [invalid, setInvalid] = useState(false)
  const current = selected(choice)

  const pick = (option: Option) => {
    if (option === 'none') onChange({ kind: 'none' })
    else if (option === 'custom') onChange({ kind: 'custom', amount: parseTip(typed) ?? 0 })
    else onChange({ kind: 'percent', percent: option })
  }

  const onType = (value: string) => {
    setTyped(value)
    const amount = value.trim() === '' ? 0 : parseTip(value)
    setInvalid(amount === null)
    onChange({ kind: 'custom', amount: amount ?? 0 })
  }

  const label = (option: Option) =>
    option === 'none' ? t('bill.tip.none') : option === 'custom' ? t('bill.tip.custom') : formatPercent(option / 100)

  return (
    <section className="flex flex-col gap-2.5" aria-labelledby="bill-tip">
      <h2 id="bill-tip" className="text-15 font-bold">{t('bill.tip.title')}</h2>
      <div className="grid grid-cols-4 gap-2">
        {OPTIONS.map((option) => {
          const on = option === current
          return (
            <button
              key={String(option)}
              type="button"
              aria-pressed={on}
              onClick={() => pick(option)}
              className={[
                'h-12 rounded-lg text-14 font-semibold text-light-text tabular-nums',
                on ? 'border-2 border-ember bg-ember-soft-light' : 'border border-light-border-strong bg-light-surface',
                focusVisible,
              ].join(' ')}
            >
              {label(option)}
            </button>
          )
        })}
      </div>
      {current === 'custom' && (
        <div className="flex flex-col gap-1">
          <label htmlFor={inputId} className="text-13 text-light-text-muted">{t('bill.tip.customLabel')}</label>
          <div className="relative">
            <input
              id={inputId}
              type="text"
              // The numeric keyboard with a decimal key; the comma is read as the decimal point.
              inputMode="decimal"
              autoComplete="off"
              autoFocus
              value={typed}
              onChange={(e) => onType(e.target.value)}
              aria-invalid={invalid}
              aria-describedby={invalid ? errorId : undefined}
              placeholder="0,00"
              className="h-touch w-full rounded-lg border border-light-border-strong bg-light-surface pl-3 pr-9 text-16 tabular-nums text-light-text"
            />
            <span aria-hidden="true" className="pointer-events-none absolute inset-y-0 right-3 flex items-center text-15 text-light-text-muted">€</span>
          </div>
          {invalid && <p id={errorId} role="alert" className="text-13 text-state-late-fg">{t('bill.tip.customInvalid')}</p>}
        </div>
      )}
    </section>
  )
}
