import { beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { MemoryRouter } from 'react-router-dom'
import DemoPage from './DemoPage'
import type { DemoInfo } from './api'

const { get } = vi.hoisted(() => ({ get: vi.fn() }))
vi.mock('@shared/api/axios', () => ({ apiClient: { get } }))

const INFO: DemoInfo = {
  resetTime: '04:00',
  timeZone:  'Europe/Madrid',
  tables: [
    { name: 'Mesa 1',  menuUrl: 'https://app.example.org/menu/DEMOTABLE001', qrPngBase64: 'AAA' },
    { name: 'Mesa 10', menuUrl: 'https://app.example.org/menu/DEMOTABLE010', qrPngBase64: 'BBB' },
  ],
}

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter><DemoPage /></MemoryRouter>
    </QueryClientProvider>,
  )
}

describe('DemoPage', () => {
  beforeEach(() => get.mockReset())

  it('shows each table with its QR code and a link that opens it on this phone', async () => {
    get.mockResolvedValue({ data: INFO })
    renderPage()

    const qr = await screen.findByAltText('Código QR de Mesa 1')
    expect(qr).toHaveAttribute('src', 'data:image/png;base64,AAA')
    expect(screen.getByRole('link', { name: 'Abrir Mesa 10 en este dispositivo' }))
      .toHaveAttribute('href', '/menu/DEMOTABLE010')
    expect(screen.getByText(/a las 04:00/)).toBeInTheDocument()
  })

  it('says when the tables cannot load and tries again on request', async () => {
    get.mockRejectedValueOnce(new Error('offline')).mockResolvedValueOnce({ data: INFO })
    renderPage()

    expect(await screen.findByRole('alert')).toHaveTextContent('No se han podido cargar las mesas de la demo.')
    await userEvent.click(screen.getByRole('button', { name: 'Reintentar' }))

    expect(await screen.findByAltText('Código QR de Mesa 1')).toBeInTheDocument()
  })
})
