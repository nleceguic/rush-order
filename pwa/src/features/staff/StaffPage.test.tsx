import { expect, it } from 'vitest'
import { render, screen } from '@testing-library/react'
import StaffPage from './StaffPage'

it('sends the staff to the desktop app of the latest release', () => {
  render(<StaffPage />)

  expect(screen.getByRole('heading', { level: 1, name: 'Entra desde la aplicación de escritorio' })).toBeInTheDocument()
  const latest = 'https://github.com/nleceguic/rush-order/releases/latest'
  expect(screen.getByRole('link', { name: 'Descargar para Windows' }))
    .toHaveAttribute('href', `${latest}/download/RushOrderDesktop-win-Setup.exe`)
  expect(screen.getByRole('link', { name: 'Descargar para Linux' }))
    .toHaveAttribute('href', `${latest}/download/RushOrderDesktop.AppImage`)
  expect(screen.getByRole('link', { name: 'Ver la última versión en GitHub' })).toHaveAttribute('href', latest)
})
