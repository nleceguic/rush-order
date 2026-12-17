import { describe, it, expect } from 'vitest'
import { renderHook, waitFor } from '@testing-library/react'
import { useAfterPaint } from './useAfterPaint'

describe('useAfterPaint', () => {
  it('waits for the content to be ready, then turns true after a paint and stays true', async () => {
    const { result, rerender } = renderHook(({ ready }) => useAfterPaint(ready), { initialProps: { ready: false } })

    await new Promise((resolve) => setTimeout(resolve, 50))
    expect(result.current).toBe(false)

    rerender({ ready: true })
    expect(result.current).toBe(false)
    await waitFor(() => expect(result.current).toBe(true))

    rerender({ ready: false })
    expect(result.current).toBe(true)
  })
})
