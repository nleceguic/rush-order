import { useState } from 'react'
import { describe, expect, it } from 'vitest'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { RadioCard, RadioCardGroup } from './RadioCard'
import { focusVisible } from './focus'

function Harness() {
  const [size, setSize] = useState('half')
  return (
    <RadioCardGroup aria-label="Tamaño" value={size} onValueChange={setSize}>
      <RadioCard value="half" label="Media ración" trailing="5,50 €" />
      <RadioCard value="full" label="Ración" description="Para compartir" trailing="8,50 €" />
    </RadioCardGroup>
  )
}

describe('RadioCard', () => {
  it('is a radio group with one card checked', () => {
    render(<Harness />)
    expect(screen.getByRole('radiogroup', { name: 'Tamaño' })).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: /Media ración/ })).toBeChecked()
    // jsdom applies no stylesheet, so the label and description spans stay inline and their
    // text joins without the space a browser puts between the two flex items.
    expect(screen.getByRole('radio', { name: /Ración\s*Para compartir/ })).not.toBeChecked()
  })

  it('checks a card on click', async () => {
    render(<Harness />)
    await userEvent.click(screen.getByRole('radio', { name: /Para compartir/ }))
    expect(screen.getByRole('radio', { name: /Para compartir/ })).toBeChecked()
    expect(screen.getByRole('radio', { name: /Media ración/ })).not.toBeChecked()
  })

  it('takes keyboard focus on the checked card, 56 px tall, with a focus ring', async () => {
    render(<Harness />)
    await userEvent.tab()
    const checked = screen.getByRole('radio', { name: /Media ración/ })
    expect(checked).toHaveFocus()
    expect(checked).toHaveClass('min-h-touch-large')
    expect(checked.className).toContain(focusVisible)
  })

  it('moves the choice with the arrow keys', async () => {
    render(<Harness />)
    await userEvent.tab()

    // Radix moves focus on the next tick and checks the card if the key is still down then,
    // as it is for a person; release it afterwards.
    await userEvent.keyboard('{ArrowDown>}')
    await waitFor(() => expect(screen.getByRole('radio', { name: /Para compartir/ })).toBeChecked())
    await userEvent.keyboard('{/ArrowDown}')
    expect(screen.getByRole('radio', { name: /Para compartir/ })).toHaveFocus()
  })
})
