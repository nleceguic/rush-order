import { describe, expect, it, vi } from 'vitest'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Button, type ButtonVariant } from './Button'
import { focusVisible } from './focus'

describe('Button', () => {
  it.each<ButtonVariant>(['primary', 'secondary', 'ghost', 'danger'])('renders the %s variant', (variant) => {
    render(<Button variant={variant}>Enviar</Button>)
    expect(screen.getByRole('button', { name: 'Enviar' })).toHaveAttribute('data-variant', variant)
  })

  it('is 44 px tall by default and 56 px when asked', () => {
    render(<><Button>Normal</Button><Button size={56}>Grande</Button></>)
    expect(screen.getByRole('button', { name: 'Normal' })).toHaveClass('min-h-touch')
    expect(screen.getByRole('button', { name: 'Grande' })).toHaveClass('min-h-touch-large')
  })

  it('shows a keyboard focus ring and is reachable with Tab', async () => {
    render(<Button>Enviar</Button>)
    const button = screen.getByRole('button', { name: 'Enviar' })
    expect(button.className).toContain(focusVisible)
    await userEvent.tab()
    expect(button).toHaveFocus()
  })

  it('is a plain button, so it never submits a form by accident', () => {
    render(<Button>Enviar</Button>)
    expect(screen.getByRole('button')).toHaveAttribute('type', 'button')
  })

  it('ignores clicks and reports busy while loading', async () => {
    const onClick = vi.fn()
    render(<Button loading onClick={onClick}>Enviar</Button>)
    const button = screen.getByRole('button', { name: 'Enviar' })
    await userEvent.click(button)
    expect(onClick).not.toHaveBeenCalled()
    expect(button).toBeDisabled()
    expect(button).toHaveAttribute('aria-busy', 'true')
  })
})
