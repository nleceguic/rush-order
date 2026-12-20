import { beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { AxiosError, type AxiosResponse } from 'axios'
import { MemoryRouter } from 'react-router-dom'
import ResetPasswordPage from './ResetPasswordPage'

const { post } = vi.hoisted(() => ({ post: vi.fn() }))
vi.mock('@shared/api/axios', () => ({ apiClient: { post } }))

function renderPage(url = '/reset-password?token=abc') {
  render(
    <QueryClientProvider client={new QueryClient()}>
      <MemoryRouter initialEntries={[url]}><ResetPasswordPage /></MemoryRouter>
    </QueryClientProvider>,
  )
}

async function submit(password: string, repeated = password) {
  await userEvent.type(screen.getByLabelText('Contraseña nueva'), password)
  await userEvent.type(screen.getByLabelText('Repite la contraseña'), repeated)
  await userEvent.click(screen.getByRole('button', { name: 'Guardar contraseña' }))
}

const refused = (status: number, data: unknown = {}) =>
  new AxiosError('refused', undefined, undefined, undefined, { status, data } as AxiosResponse)

describe('ResetPasswordPage', () => {
  // In braces: what beforeEach returns is run as its cleanup, and that would call the mock.
  beforeEach(() => { post.mockReset() })

  it('saves the password and sends the staff to the desktop app', async () => {
    post.mockResolvedValue({})
    renderPage()
    await submit('nueva-clave')

    expect(await screen.findByRole('status')).toHaveTextContent('Ya puedes entrar desde la aplicación de escritorio')
    expect(post).toHaveBeenCalledWith('/v1/auth/reset-password', { token: 'abc', newPassword: 'nueva-clave' })
    expect(screen.getByRole('link')).toHaveAttribute('href', '/staff')
  })

  it.each([
    ['corta', 'corta', 'La contraseña necesita al menos 8 caracteres.'],
    ['nueva-clave', 'otra-clave', 'Las dos contraseñas no coinciden.'],
  ])('does not send %s / %s', async (password, repeated, message) => {
    renderPage()
    await submit(password, repeated)

    expect(screen.getByRole('alert')).toHaveTextContent(message)
    expect(post).not.toHaveBeenCalled()
  })

  it('says a used or expired link no longer works', async () => {
    post.mockRejectedValue(refused(422, { code: 'password_reset.invalid_token' }))
    renderPage()
    await submit('nueva-clave')

    expect(await screen.findByRole('alert')).toHaveTextContent('ha caducado o ya se ha usado')
    expect(screen.queryByRole('button', { name: 'Guardar contraseña' })).not.toBeInTheDocument()
  })

  it('asks to wait after too many attempts', async () => {
    post.mockRejectedValue(refused(429))
    renderPage()
    await submit('nueva-clave')

    expect(await screen.findByRole('alert')).toHaveTextContent('Demasiados intentos')
  })

  it('keeps the form to try again when the API cannot be reached', async () => {
    post.mockRejectedValueOnce(new AxiosError('offline')).mockResolvedValueOnce({})
    renderPage()
    await submit('nueva-clave')
    expect(await screen.findByRole('alert')).toHaveTextContent('Comprueba la conexión')

    await userEvent.click(screen.getByRole('button', { name: 'Guardar contraseña' }))
    expect(await screen.findByRole('status')).toBeInTheDocument()
  })

  it('does not offer the form without a token', () => {
    renderPage('/reset-password')

    expect(screen.getByRole('alert')).toBeInTheDocument()
    expect(screen.queryByLabelText('Contraseña nueva')).not.toBeInTheDocument()
  })
})
