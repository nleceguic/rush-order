import type { ButtonHTMLAttributes, ReactNode, Ref } from 'react'
import { focusVisible } from './focus'

export type IconButtonVariant = 'secondary' | 'primary' | 'ghost'

interface IconButtonProps extends Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'aria-label' | 'children'> {
  // An icon has no text, so the name screen readers announce is mandatory.
  'aria-label': string
  ref?:         Ref<HTMLButtonElement>
  variant?:     IconButtonVariant
  children:     ReactNode
}

const VARIANTS: Record<IconButtonVariant, string> = {
  secondary: 'bg-light-surface text-light-text border border-light-border hover:bg-light-bg',
  primary:   'bg-ember text-on-ember hover:brightness-95',
  ghost:     'bg-transparent text-light-text hover:bg-light-divider',
}

export function IconButton({
  variant = 'secondary',
  type    = 'button',
  className = '',
  children,
  ...rest
}: IconButtonProps) {
  return (
    <button
      {...rest}
      type={type}
      className={[
        'inline-flex h-touch w-touch shrink-0 items-center justify-center rounded-pill transition-colors',
        'disabled:cursor-not-allowed disabled:opacity-50',
        focusVisible,
        VARIANTS[variant],
        className,
      ].join(' ')}
    >
      {children}
    </button>
  )
}
