import { act, renderHook } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { apiClient } from '@shared/api/axios'
import { useAuthStore, type AuthUser } from '@shared/store/authStore'
import { useCartStore } from '@shared/store/cartStore'
import { useCheckout } from './useCheckout'

vi.mock('@shared/api/axios', () => ({ apiClient: { post: vi.fn() } }))
vi.mock('@features/recommendations/hooks/useExperiment', () => ({
  CART_RECOMMENDATIONS_EXPERIMENT_KEY: 'cart',
  useExperiment: () => ({ track: vi.fn() }),
}))

const user: AuthUser = {
  id:                    'c1',
  email:                 'ana@example.com',
  fullName:              'Ana López',
  loyaltyPoints:         1000,
  loyaltyLevel:          'Silver',
  dietaryPrefs:          [],
  favoriteRestaurantIds: [],
  notifyOrderReady:      true,
  notifyPromotions:      false,
}

describe('useCheckout', () => {
  beforeEach(() => {
    vi.mocked(apiClient.post).mockResolvedValue({ data: { orderId: 'o1', orderNumber: '#2026-0001' } })
    useAuthStore.setState({ user })
    useCartStore.setState({ restaurantId: 'r1', tableId: 't1', items: [] })
  })

  it('sends the redeemed points to the versioned orders endpoint', async () => {
    const { result } = renderHook(() => useCheckout())

    act(() => result.current.setRedeemedPoints(200))
    await act(() => result.current.confirmOrder('online'))

    expect(apiClient.post).toHaveBeenCalledWith('/v1/orders', expect.objectContaining({
      tableId:        't1',
      source:         'QR',
      redeemedPoints: 200,
    }))
  })

  it('takes the spent points off the local balance once the order is accepted', async () => {
    const { result } = renderHook(() => useCheckout())

    act(() => result.current.setRedeemedPoints(200))
    await act(() => result.current.confirmOrder('online'))

    expect(useAuthStore.getState().user?.loyaltyPoints).toBe(800)
    expect(result.current.redeemedPoints).toBe(0)
  })

  it('keeps the balance when the order is rejected', async () => {
    vi.mocked(apiClient.post).mockRejectedValueOnce(new Error('422'))
    const { result } = renderHook(() => useCheckout())

    act(() => result.current.setRedeemedPoints(200))
    await act(() => result.current.confirmOrder('online'))

    expect(useAuthStore.getState().user?.loyaltyPoints).toBe(1000)
    expect(result.current.error).not.toBeNull()
  })
})
