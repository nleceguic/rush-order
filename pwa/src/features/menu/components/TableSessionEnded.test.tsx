import { describe, it, expect, vi, beforeEach } from 'vitest'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import '@app/i18n'
import i18n from '@app/i18n'
import { TableSessionEnded } from './TableSessionEnded'

const { renewTableSession } = vi.hoisted(() => ({ renewTableSession: vi.fn<[], Promise<string>>() }))
vi.mock('@shared/api/tableSession', () => ({ renewTableSession }))

describe('TableSessionEnded', () => {
  beforeEach(async () => {
    renewTableSession.mockReset()
    await i18n.changeLanguage('es')
  })

  it('asks the guest to scan again and offers to resume an expired session', async () => {
    renewTableSession.mockResolvedValue('new-token')
    render(<TableSessionEnded reason="inactive" />)

    expect(screen.getByRole('heading', { name: 'Tu sesión en la mesa ha terminado' })).toBeInTheDocument()
    expect(screen.getByText(/Escanea de nuevo el código QR de tu mesa/)).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'Volver a la carta' }))
    expect(renewTableSession).toHaveBeenCalledTimes(1)
  })

  it('only asks for the new code when the scanned one is no longer valid', () => {
    render(<TableSessionEnded reason="invalidQr" />)

    expect(screen.getByText(/Este código QR ya no es válido/)).toBeInTheDocument()
    expect(screen.queryByRole('button')).not.toBeInTheDocument()
  })
})
