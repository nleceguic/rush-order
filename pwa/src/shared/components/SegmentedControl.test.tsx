import { useState } from 'react'
import { describe, expect, it } from 'vitest'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { SegmentedControl } from './SegmentedControl'
import { focusVisible } from './focus'

type Mode = 'all' | 'split' | 'items'
const OPTIONS = [
  { value: 'all', label: 'Todo' },
  { value: 'split', label: 'A partes' },
  { value: 'items', label: 'Por platos' },
] as const

function Harness() {
  const [mode, setMode] = useState<Mode>('all')
  return (
    <>
      <SegmentedControl aria-label="Cómo pagar" options={OPTIONS} value={mode} onValueChange={setMode} />
      <p>Modo: {mode}</p>
    </>
  )
}

describe('SegmentedControl', () => {
  it('shows every option with the current one checked', () => {
    render(<Harness />)
    expect(screen.getByRole('radiogroup', { name: 'Cómo pagar' })).toBeInTheDocument()
    expect(screen.getAllByRole('radio')).toHaveLength(3)
    expect(screen.getByRole('radio', { name: 'Todo' })).toBeChecked()
  })

  it('changes the value on click', async () => {
    render(<Harness />)
    await userEvent.click(screen.getByRole('radio', { name: 'Por platos' }))
    expect(screen.getByText('Modo: items')).toBeInTheDocument()
  })

  it('has 44 px segments with a keyboard focus ring', async () => {
    render(<Harness />)
    await userEvent.tab()
    const current = screen.getByRole('radio', { name: 'Todo' })
    expect(current).toHaveFocus()
    expect(current).toHaveClass('h-touch')
    expect(current.className).toContain(focusVisible)
  })

  it('moves to the next option and chooses it with each arrow key, as a radio group does', async () => {
    render(<Harness />)
    await userEvent.tab()
    await userEvent.keyboard('{ArrowRight}')
    expect(screen.getByRole('radio', { name: 'A partes' })).toHaveFocus()
    expect(screen.getByText('Modo: split')).toBeInTheDocument()
    await userEvent.keyboard('{ArrowRight}')
    expect(screen.getByText('Modo: items')).toBeInTheDocument()
    await userEvent.keyboard('{ArrowLeft}')
    expect(screen.getByText('Modo: split')).toBeInTheDocument()
  })
})
