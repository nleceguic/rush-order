import { useRef } from 'react'
import * as RadioGroup from '@radix-ui/react-radio-group'
import { focusVisible } from './focus'

export interface SegmentedOption<T extends string> {
  value: T
  label: string
}

interface SegmentedControlProps<T extends string> {
  options:       readonly SegmentedOption<T>[]
  value:         T
  onValueChange: (value: T) => void
  'aria-label':  string
  className?:    string
}

const ARROW_KEYS = ['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown']

/**
 * Two to four mutually exclusive modes side by side (how to pay, the language). It is a radio
 * group, not tabs: the screen decides what changes, there is no tab panel to point at.
 */
export function SegmentedControl<T extends string>({
  options,
  value,
  onValueChange,
  className = '',
  ...rest
}: SegmentedControlProps<T>) {
  // An arrow key moves to the next option and chooses it, as radio groups do. Radix moves focus in
  // a timeout that lands after the key is released, by when its own "arrow pressed" flag is reset,
  // so the first press only moved focus. The arrow is noted here instead, and the option the
  // focus lands on takes it.
  const arrowPressed = useRef(false)
  return (
    <RadioGroup.Root
      {...rest}
      onKeyDownCapture={(event) => { arrowPressed.current = ARROW_KEYS.includes(event.key) }}
      onPointerDownCapture={() => { arrowPressed.current = false }}
      value={value}
      // Radix hands back the string of an item, and every item is one of the options.
      onValueChange={(next) => onValueChange(next as T)}
      orientation="horizontal"
      className={['grid auto-cols-fr grid-flow-col gap-1 rounded-xl bg-light-border p-1', className].join(' ')}
    >
      {options.map((option) => (
        <RadioGroup.Item
          key={option.value}
          value={option.value}
          onFocus={() => {
            if (!arrowPressed.current) return
            arrowPressed.current = false
            if (option.value !== value) onValueChange(option.value)
          }}
          className={[
            'h-touch rounded-md px-3 text-14 font-semibold transition-colors',
            'text-light-text-muted data-[state=checked]:bg-light-surface data-[state=checked]:text-light-text data-[state=checked]:shadow-xs',
            focusVisible,
          ].join(' ')}
        >
          {option.label}
        </RadioGroup.Item>
      ))}
    </RadioGroup.Root>
  )
}
