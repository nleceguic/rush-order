import { describe, expect, it, vi } from 'vitest'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Search } from 'lucide-react'
import { IconButton } from './IconButton'
import { focusVisible } from './focus'

describe('IconButton', () => {
  it('is named by its aria-label and is 44 px square', () => {
    render(<IconButton aria-label="Buscar en la carta"><Search aria-hidden="true" /></IconButton>)
    const button = screen.getByRole('button', { name: 'Buscar en la carta' })
    expect(button).toHaveClass('h-touch', 'w-touch')
  })

  it('requires the aria-label at compile time', () => {
    // @ts-expect-error an icon-only button without a name does not compile
    render(<IconButton><Search /></IconButton>)
  })

  it('clicks and takes keyboard focus', async () => {
    const onClick = vi.fn()
    render(<IconButton aria-label="Volver" onClick={onClick}><Search aria-hidden="true" /></IconButton>)
    const button = screen.getByRole('button', { name: 'Volver' })
    expect(button.className).toContain(focusVisible)
    await userEvent.tab()
    expect(button).toHaveFocus()
    await userEvent.keyboard('{Enter}')
    expect(onClick).toHaveBeenCalledTimes(1)
  })
})
