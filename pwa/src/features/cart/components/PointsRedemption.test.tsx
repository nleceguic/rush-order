import { act, render, screen } from '@testing-library/react'
import i18n from 'i18next'
import { beforeEach, describe, expect, it } from 'vitest'
import { useAuthStore, type AuthUser } from '@shared/store/authStore'
import { PointsRedemption } from './PointsRedemption'

const user: AuthUser = {
  id:                    'u1',
  email:                 'cliente@example.com',
  fullName:              'Cliente',
  loyaltyPoints:         12_500,
  loyaltyLevel:          'Gold',
  dietaryPrefs:          [],
  favoriteRestaurantIds: [],
  notifyOrderReady:      false,
  notifyPromotions:      false,
}

const text = (el: HTMLElement) => el.textContent?.replace(/\s/g, ' ')

describe('PointsRedemption', () => {
  beforeEach(() => {
    useAuthStore.setState({ user })
  })

  it('shows the balance and the redeemable value in the app language', () => {
    render(<PointsRedemption cartTotal={50} redeemedPoints={0} onChange={() => {}} />)

    expect(text(screen.getByText(/^Tienes/))).toBe('Tienes 12.500 puntos')
    expect(text(screen.getByText(/^Valor máximo/))).toBe('Valor máximo canjeable: 10,00 €')
    expect(screen.getByRole('slider', { name: 'Puntos a canjear' })).toBeInTheDocument()
  })

  it('switches copy and number format with the language', async () => {
    render(<PointsRedemption cartTotal={50} redeemedPoints={500} onChange={() => {}} />)

    await act(() => i18n.changeLanguage('en'))

    expect(text(screen.getByText(/^You have/))).toBe('You have 12,500 points')
    expect(text(screen.getByText(/^500 pts =/))).toBe('500 pts = €5.00')
    expect(screen.getByRole('button', { name: "Don't redeem points" })).toBeInTheDocument()
  })
})
