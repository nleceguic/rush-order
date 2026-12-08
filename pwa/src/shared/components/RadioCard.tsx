import type { ReactNode } from 'react'
import * as RadioGroup from '@radix-ui/react-radio-group'
import { focusVisible } from './focus'

// A visible heading names the group through aria-labelledby; without one, aria-label does.
type GroupName = { 'aria-label': string } | { 'aria-labelledby': string }

type RadioCardGroupProps = GroupName & {
  value:         string
  onValueChange: (value: string) => void
  children:      ReactNode
  className?:    string
}

/** One choice out of a few, shown as cards: a dish size, a way to pay. Arrow keys move between them. */
export function RadioCardGroup({ className = '', children, ...rest }: RadioCardGroupProps) {
  return (
    <RadioGroup.Root {...rest} className={['flex flex-col gap-2', className].join(' ')}>
      {children}
    </RadioGroup.Root>
  )
}

interface RadioCardProps {
  value:        string
  label:        ReactNode
  description?: ReactNode
  // Right-hand detail such as the price difference.
  trailing?:    ReactNode
  disabled?:    boolean
}

export function RadioCard({ value, label, description, trailing, disabled }: RadioCardProps) {
  return (
    <RadioGroup.Item
      value={value}
      disabled={disabled}
      className={[
        'group flex min-h-touch-large w-full items-center gap-3 rounded-xl border px-4 py-2 text-left text-light-text transition-colors',
        'border-light-border-strong bg-light-surface',
        'data-[state=checked]:border-2 data-[state=checked]:border-ember data-[state=checked]:bg-ember-soft-light',
        'disabled:cursor-not-allowed disabled:opacity-50',
        focusVisible,
      ].join(' ')}
    >
      <span
        aria-hidden="true"
        className="h-5 w-5 shrink-0 rounded-pill border-2 border-light-text-faint group-data-[state=checked]:border-6 group-data-[state=checked]:border-ember"
      />
      <span className="flex min-w-0 flex-1 flex-col">
        <span className="text-15 font-semibold">{label}</span>
        {description !== undefined && <span className="text-13 text-light-text-muted">{description}</span>}
      </span>
      {trailing !== undefined && <span className="shrink-0 text-15 font-semibold tabular-nums">{trailing}</span>}
    </RadioGroup.Item>
  )
}
