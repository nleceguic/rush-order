import { describe, expect, it } from 'vitest'
import { render, screen } from '@testing-library/react'
import { StatusDot, type Status } from './StatusDot'

describe('StatusDot', () => {
  it.each<[Status, string]>([
    ['new', 'state-new'],
    ['cooking', 'state-cooking'],
    ['ready', 'state-ready'],
    ['late', 'state-late'],
    ['bill-requested', 'state-bill-requested'],
  ])('shows %s with its dot, its label and its colours', (status, token) => {
    render(<StatusDot status={status} label="Etiqueta" />)
    const badge = screen.getByText('Etiqueta')
    expect(badge).toHaveClass(`text-${token}-fg`, `bg-${token}-bg`)
    expect(badge.querySelector('[aria-hidden="true"]')).toHaveClass('bg-current')
  })

  it('drops the pill background on dark surfaces', () => {
    render(<StatusDot status="cooking" label="En cocina" variant="plain" />)
    const badge = screen.getByText('En cocina')
    expect(badge).toHaveClass('text-state-cooking-fg')
    expect(badge).not.toHaveClass('bg-state-cooking-bg')
  })

  it('is not focusable: it is a label, not a control', () => {
    render(<StatusDot status="ready" label="Listo" />)
    expect(screen.getByText('Listo')).not.toHaveAttribute('tabindex')
    expect(screen.queryByRole('button')).not.toBeInTheDocument()
  })
})
