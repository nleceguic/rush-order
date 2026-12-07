import { describe, it, expect } from 'vitest'
import { kitchenStatus } from './kitchenHours'

// 2026-07-15 is summer time in Madrid (UTC+2).
const at = (utc: string) => new Date(`2026-07-15T${utc}:00Z`)

describe('kitchenStatus', () => {
  it('is open between opening and closing time on the restaurant clock', () => {
    expect(kitchenStatus('13:00', '23:30', 'Europe/Madrid', at('11:00')))
      .toEqual({ open: true, closesAt: '23:30' })
  })

  it('is closed before opening and says when it opens', () => {
    expect(kitchenStatus('13:00', '23:30', 'Europe/Madrid', at('10:59')))
      .toEqual({ open: false, opensAt: '13:00' })
  })

  it('closes exactly at closing time', () => {
    expect(kitchenStatus('13:00', '23:30', 'Europe/Madrid', at('21:30')).open).toBe(false)
    expect(kitchenStatus('13:00', '23:30', 'Europe/Madrid', at('21:29')).open).toBe(true)
  })

  it('uses the restaurant zone, not the phone zone', () => {
    // 12:30 UTC is 14:30 in Madrid but 21:30 in Tokyo.
    expect(kitchenStatus('13:00', '15:00', 'Europe/Madrid', at('12:30')).open).toBe(true)
    expect(kitchenStatus('13:00', '15:00', 'Asia/Tokyo',    at('12:30')).open).toBe(false)
  })

  it('handles a kitchen that closes after midnight', () => {
    expect(kitchenStatus('20:00', '01:00', 'Europe/Madrid', at('22:30')).open).toBe(true)  // 00:30
    expect(kitchenStatus('20:00', '01:00', 'Europe/Madrid', at('23:30')).open).toBe(false) // 01:30
    expect(kitchenStatus('20:00', '01:00', 'Europe/Madrid', at('17:00')).open).toBe(false) // 19:00
  })

  it('treats equal opening and closing times as always open', () => {
    expect(kitchenStatus('00:00', '00:00', 'Europe/Madrid', at('03:00')))
      .toEqual({ open: true, closesAt: null })
  })

  it('falls back to the phone clock when the zone is unknown', () => {
    expect(() => kitchenStatus('13:00', '23:30', 'Not/AZone', at('12:00'))).not.toThrow()
  })
})
