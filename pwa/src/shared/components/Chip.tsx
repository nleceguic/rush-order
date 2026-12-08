import type { ReactNode } from 'react'
import { focusVisible } from './focus'

export type ChipTone = 'vegan' | 'popular' | 'gluten-free' | 'allergen'

const TONES: Record<ChipTone, string> = {
  vegan:         'bg-tag-vegan-bg text-tag-vegan-fg',
  popular:       'bg-tag-popular-bg text-tag-popular-fg',
  'gluten-free': 'bg-tag-gluten-free-bg text-tag-gluten-free-fg',
  allergen:      'bg-tag-allergen-bg text-tag-allergen-fg border border-tag-allergen-border',
}

interface TagChipProps {
  variant:   'tag'
  tone:      ChipTone
  children:  ReactNode
  className?: string
}

interface FilterChipProps {
  variant:   'filter'
  id?:       string
  // Smaller type for secondary filters that sit beside the main chips.
  compact?:  boolean
  selected:  boolean
  onClick:   () => void
  disabled?: boolean
  children:  ReactNode
  className?: string
}

export type ChipProps = TagChipProps | FilterChipProps

/** A dish tag (read-only label) or a filter the guest turns on and off. */
export function Chip(props: ChipProps) {
  if (props.variant === 'tag') {
    return (
      <span
        className={[
          'inline-flex items-center rounded-pill px-2 py-1 text-12 font-semibold leading-none',
          TONES[props.tone],
          props.className ?? '',
        ].join(' ')}
      >
        {props.children}
      </span>
    )
  }

  const { id, compact = false, selected, onClick, disabled, children, className = '' } = props
  return (
    <button
      id={id}
      type="button"
      aria-pressed={selected}
      onClick={onClick}
      disabled={disabled}
      className={[
        'inline-flex h-touch shrink-0 items-center gap-2 rounded-pill border transition-colors',
        compact ? 'px-3.5 text-13 font-medium' : 'px-4 text-14 font-semibold',
        'disabled:cursor-not-allowed disabled:opacity-50',
        selected
          ? 'border-light-inverse bg-light-inverse text-light-surface'
          : 'border-light-border-strong bg-light-surface text-light-text hover:bg-light-bg',
        focusVisible,
        className,
      ].join(' ')}
    >
      {children}
    </button>
  )
}
