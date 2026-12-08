import { forwardRef } from 'react'
import { Check } from 'lucide-react'
import * as Checkbox from '@radix-ui/react-checkbox'
import { useTranslation } from 'react-i18next'
import { RadioCard, RadioCardGroup } from '@shared/components/RadioCard'
import { formatCurrency } from '@shared/utils/format'
import { selectionLimit } from '../utils/options'
import type { ProductOption, ProductOptionGroup } from '../types'

interface OptionGroupFieldProps {
  group:     ProductOptionGroup
  picked:    string[]
  // Full price of the dish with this option, for the group that sets the dish price.
  basePrice: number | undefined
  onToggle:  (optionId: string) => void
}

const LEGEND = 'text-13 font-semibold uppercase tracking-[0.06em] text-light-text-muted'

/** One option group of a dish: a single choice as radio cards, extras as checkbox cards. */
export const OptionGroupField = forwardRef<HTMLFieldSetElement, OptionGroupFieldProps>(
  function OptionGroupField({ group, picked, basePrice, onToggle }, ref) {
    const { t } = useTranslation()
    const limit = selectionLimit(group)
    const legendId = `option-group-${group.id}`

    const priceText = (option: ProductOption) => {
      if (basePrice !== undefined) return formatCurrency(basePrice + option.supplement)
      return option.supplement > 0 ? `+${formatCurrency(option.supplement)}` : undefined
    }
    const soldOut = (option: ProductOption) => (option.isAvailable ? undefined : t('menu.soldOut'))

    const hint = group.selection === 'multiple'
      ? t('menu.product.upTo', { count: limit })
      : group.required ? undefined : t('menu.product.optional')

    return (
      <fieldset ref={ref} tabIndex={-1} className="m-0 flex min-w-0 flex-col gap-2.5 border-0 p-0 outline-hidden">
        <legend id={legendId} className={`mb-2.5 p-0 ${LEGEND}`}>
          {group.name}
          {hint !== undefined && <span className="font-medium normal-case tracking-normal"> · {hint}</span>}
        </legend>

        {group.selection === 'single' ? (
          <RadioCardGroup
            value={picked[0] ?? ''}
            onValueChange={onToggle}
            aria-labelledby={legendId}
            className="gap-2.5"
          >
            {group.options.map((option) => (
              <RadioCard
                key={option.id}
                value={option.id}
                label={option.name}
                disabled={!option.isAvailable}
                {...withDefined('description', soldOut(option))}
                {...withDefined('trailing', priceText(option))}
              />
            ))}
          </RadioCardGroup>
        ) : (
          <div className="flex flex-col gap-2.5">
            {group.options.map((option) => {
              const checked = picked.includes(option.id)
              const full = !checked && picked.length >= limit
              const price = priceText(option)
              const note = soldOut(option)
              return (
                <label
                  key={option.id}
                  className={[
                    'flex min-h-touch-large items-center gap-3 rounded-xl border px-4 py-2 text-light-text transition-colors',
                    checked
                      ? 'border-2 border-ember bg-ember-soft-light'
                      : 'border-light-border-strong bg-light-surface',
                    !option.isAvailable || full ? 'cursor-not-allowed opacity-50' : 'cursor-pointer',
                    'has-[:focus-visible]:outline-2 has-[:focus-visible]:outline-offset-2 has-[:focus-visible]:outline-ember',
                  ].join(' ')}
                >
                  <Checkbox.Root
                    checked={checked}
                    disabled={!option.isAvailable || full}
                    onCheckedChange={() => onToggle(option.id)}
                    className={[
                      'flex h-5 w-5 shrink-0 items-center justify-center rounded-sm border-2 outline-hidden',
                      'border-light-text-faint data-[state=checked]:border-ember data-[state=checked]:bg-ember',
                    ].join(' ')}
                  >
                    <Checkbox.Indicator>
                      <Check aria-hidden="true" className="h-3.5 w-3.5 text-on-ember" strokeWidth={3} />
                    </Checkbox.Indicator>
                  </Checkbox.Root>
                  <span className="flex min-w-0 flex-1 flex-col">
                    <span className="text-15 font-semibold">{option.name}</span>
                    {note !== undefined && <span className="text-13 text-light-text-muted">{note}</span>}
                  </span>
                  {price !== undefined && (
                    <span className="shrink-0 text-15 font-semibold tabular-nums">{price}</span>
                  )}
                </label>
              )
            })}
          </div>
        )}
      </fieldset>
    )
  },
)

// exactOptionalPropertyTypes: leave a prop out rather than pass undefined.
function withDefined<K extends string, V>(key: K, value: V | undefined): Partial<Record<K, V>> {
  return value === undefined ? {} : ({ [key]: value } as Record<K, V>)
}
