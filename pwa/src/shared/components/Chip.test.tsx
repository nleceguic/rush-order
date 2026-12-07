import { describe, expect, it, vi } from 'vitest'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Chip } from './Chip'
import { focusVisible } from './focus'

describe('Chip', () => {
  it('renders a tag as plain text in its tone', () => {
    render(<Chip variant="tag" tone="vegan">Vegano</Chip>)
    const tag = screen.getByText('Vegano')
    expect(tag.tagName).toBe('SPAN')
    expect(tag).toHaveClass('bg-tag-vegan-bg', 'text-tag-vegan-fg')
    expect(screen.queryByRole('button')).not.toBeInTheDocument()
  })

  it('outlines allergen tags', () => {
    render(<Chip variant="tag" tone="allergen">Gluten</Chip>)
    expect(screen.getByText('Gluten')).toHaveClass('border-tag-allergen-border')
  })

  it('renders a filter as a toggle button that reports its state', async () => {
    const onClick = vi.fn()
    const { rerender } = render(<Chip variant="filter" selected={false} onClick={onClick}>Sin gluten</Chip>)
    const filter = screen.getByRole('button', { name: 'Sin gluten' })
    expect(filter).toHaveAttribute('aria-pressed', 'false')
    expect(filter).toHaveClass('h-touch')
    expect(filter.className).toContain(focusVisible)

    await userEvent.click(filter)
    expect(onClick).toHaveBeenCalledTimes(1)

    rerender(<Chip variant="filter" selected onClick={onClick}>Sin gluten</Chip>)
    expect(filter).toHaveAttribute('aria-pressed', 'true')
  })
})
