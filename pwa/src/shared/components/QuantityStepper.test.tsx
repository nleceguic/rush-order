import { useState } from 'react'
import { describe, expect, it } from 'vitest'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QuantityStepper } from './QuantityStepper'
import { focusVisible } from './focus'

function Harness({ initial = 1, min = 0, max = 3 }: { initial?: number; min?: number; max?: number }) {
  const [value, setValue] = useState(initial)
  return <QuantityStepper value={value} onChange={setValue} min={min} max={max} />
}

describe('QuantityStepper', () => {
  it('adds and removes one at a time and announces the value', async () => {
    render(<Harness initial={1} />)
    await userEvent.click(screen.getByRole('button', { name: 'Añadir uno' }))
    expect(screen.getByRole('status')).toHaveTextContent('2')
    await userEvent.click(screen.getByRole('button', { name: 'Quitar uno' }))
    expect(screen.getByRole('status')).toHaveTextContent('1')
  })

  it('stops at the limits', async () => {
    render(<Harness initial={3} min={1} max={3} />)
    expect(screen.getByRole('button', { name: 'Añadir uno' })).toBeDisabled()
    await userEvent.click(screen.getByRole('button', { name: 'Quitar uno' }))
    await userEvent.click(screen.getByRole('button', { name: 'Quitar uno' }))
    expect(screen.getByRole('status')).toHaveTextContent('1')
    expect(screen.getByRole('button', { name: 'Quitar uno' })).toBeDisabled()
  })

  it('accepts labels that name the dish', () => {
    render(
      <QuantityStepper value={1} onChange={() => undefined}
        decreaseLabel="Quitar una croqueta" increaseLabel="Añadir una croqueta" />,
    )
    expect(screen.getByRole('button', { name: 'Quitar una croqueta' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Añadir una croqueta' })).toBeInTheDocument()
  })

  it('has 44 px buttons with a keyboard focus ring', () => {
    render(<Harness />)
    for (const button of screen.getAllByRole('button')) {
      expect(button).toHaveClass('h-touch', 'w-touch')
      expect(button.className).toContain(focusVisible)
    }
  })

  it('turns the minus into a cross at the last unit when the line can be removed', async () => {
    const removed: string[] = []
    function Removable() {
      const [value, setValue] = useState(2)
      return (
        <QuantityStepper
          value={value}
          onChange={setValue}
          min={1}
          decreaseLabel="Quitar una"
          onRemove={() => removed.push('line')}
          removeLabel="Quitar del pedido"
        />
      )
    }
    render(<Removable />)

    await userEvent.click(screen.getByRole('button', { name: 'Quitar una' }))
    const remove = screen.getByRole('button', { name: 'Quitar del pedido' })
    expect(remove).toBeEnabled()
    await userEvent.click(remove)

    expect(removed).toEqual(['line'])
    expect(screen.getByRole('status')).toHaveTextContent('1')
  })
})
