import { act, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { ToastContainer, toast } from './Toast'

// The toast store outlives each render, so every test finds its own toast by its text.
const toastWith = (text: string) => screen.getByText(text).parentElement as HTMLElement

afterEach(() => { vi.useRealTimers() })

describe('Toast', () => {
  it('announces each message in a status region, which screen readers read without moving focus', () => {
    render(<ToastContainer />)
    act(() => { toast.warning('La sesión de la mesa caduca en 5 minutos') })
    expect(screen.getByRole('status')).toContainElement(screen.getByText('La sesión de la mesa caduca en 5 minutos'))
  })

  it('keeps every kind of message on the dark surface, where its text has AA contrast', () => {
    render(<ToastContainer />)
    act(() => {
      toast.success('Hecho')
      toast.error('Ha fallado')
      toast.warning('Cuidado')
      toast.info('Dato')
    })
    for (const text of ['Hecho', 'Ha fallado', 'Cuidado', 'Dato']) {
      expect(toastWith(text)).toHaveClass('bg-light-inverse', 'text-light-inverse-text')
    }
  })

  it('closes from a 44 px button with a translated name, or on its own after a while', async () => {
    render(<ToastContainer />)
    act(() => { toast.info('Primero') })
    const close = within(toastWith('Primero')).getByRole('button', { name: 'Cerrar' })
    expect(close).toHaveClass('h-touch', 'w-touch')
    await userEvent.click(close)
    expect(screen.queryByText('Primero')).not.toBeInTheDocument()

    vi.useFakeTimers()
    act(() => { toast.info('Segundo', 1000) })
    act(() => { vi.advanceTimersByTime(1000) })
    expect(screen.queryByText('Segundo')).not.toBeInTheDocument()
  })

  it('runs its action, such as undoing a removal, and closes', async () => {
    const undo = vi.fn()
    render(<ToastContainer />)
    act(() => { toast.withAction('Has quitado Flan', { label: 'Deshacer', onClick: undo }) })
    await userEvent.click(screen.getByRole('button', { name: 'Deshacer' }))
    expect(undo).toHaveBeenCalledOnce()
    expect(screen.queryByText('Has quitado Flan')).not.toBeInTheDocument()
  })
})
