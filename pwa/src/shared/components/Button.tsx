import type { ButtonHTMLAttributes, ReactNode } from 'react'
import { focusVisible } from './focus'

export type ButtonVariant = 'primary' | 'secondary' | 'ghost' | 'danger'
export type ButtonSize    = 44 | 56

interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  variant?: ButtonVariant
  size?:    ButtonSize
  loading?: boolean
  children: ReactNode
}

const VARIANTS: Record<ButtonVariant, string> = {
  primary:   'bg-ember text-on-ember font-bold hover:brightness-95',
  secondary: 'bg-light-surface text-light-text border border-light-border-strong hover:bg-light-bg',
  ghost:     'bg-transparent text-light-text hover:bg-light-divider',
  danger:    'bg-state-late-bg text-state-late-fg border border-state-danger-border hover:brightness-110',
}

const SIZES: Record<ButtonSize, string> = {
  44: 'min-h-touch px-5 text-14 rounded-md',
  56: 'min-h-touch-large px-6 text-16 rounded-xl',
}

export function Button({
  variant = 'primary',
  size    = 44,
  loading = false,
  disabled,
  type    = 'button',
  className = '',
  children,
  ...rest
}: ButtonProps) {
  return (
    <button
      {...rest}
      type={type}
      disabled={disabled === true || loading}
      aria-busy={loading || undefined}
      data-variant={variant}
      data-size={size}
      className={[
        'inline-flex items-center justify-center gap-2 font-semibold transition-[filter,background-color] duration-150',
        'active:scale-[0.98] disabled:cursor-not-allowed disabled:opacity-50',
        focusVisible,
        VARIANTS[variant],
        SIZES[size],
        className,
      ].join(' ')}
    >
      {loading && (
        <svg className="h-4 w-4 animate-spin" viewBox="0 0 24 24" fill="none" aria-hidden="true">
          <circle className="opacity-25" cx="12" cy="12" r="10" stroke="currentColor" strokeWidth="4" />
          <path className="opacity-75" fill="currentColor" d="M4 12a8 8 0 018-8v8H4z" />
        </svg>
      )}
      {children}
    </button>
  )
}
