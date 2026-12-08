import { useState } from 'react'
import { describe, expect, it } from 'vitest'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Button } from './Button'
import { Sheet } from './Sheet'

function Harness({ description }: { description?: string }) {
  const [open, setOpen] = useState(false)
  return (
    <>
      <Button onClick={() => setOpen(true)}>Ver detalle</Button>
      <Sheet
        open={open}
        onOpenChange={setOpen}
        title="Croquetas de jamón"
        {...(description === undefined ? {} : { description })}
        footer={<Button onClick={() => setOpen(false)}>Añadir</Button>}
      >
        <p>Caseras, de bechamel cremosa.</p>
      </Sheet>
    </>
  )
}

describe('Sheet', () => {
  it('opens as a named dialog with its content and footer', async () => {
    render(<Harness description="6 unidades" />)
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'Ver detalle' }))

    const dialog = await screen.findByRole('dialog', { name: 'Croquetas de jamón' })
    expect(dialog).toHaveAccessibleDescription('6 unidades')
    expect(screen.getByText('Caseras, de bechamel cremosa.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Añadir' })).toBeInTheDocument()
  })

  it('closes with Escape and gives focus back to the trigger', async () => {
    render(<Harness />)
    const trigger = screen.getByRole('button', { name: 'Ver detalle' })
    await userEvent.click(trigger)
    await screen.findByRole('dialog')

    await userEvent.keyboard('{Escape}')

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(trigger).toHaveFocus()
  })

  it('moves focus into the sheet and keeps Tab inside it', async () => {
    render(<Harness />)
    await userEvent.click(screen.getByRole('button', { name: 'Ver detalle' }))
    const dialog = await screen.findByRole('dialog')

    await waitFor(() => expect(dialog).toContainElement(document.activeElement as HTMLElement))
    await userEvent.tab()
    await userEvent.tab()
    expect(dialog).toContainElement(document.activeElement as HTMLElement)
  })
})
