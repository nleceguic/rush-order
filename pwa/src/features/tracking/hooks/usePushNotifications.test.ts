import { describe, expect, it } from 'vitest'
import { base64UrlToBytes, isIos } from './usePushNotifications'

describe('base64UrlToBytes', () => {
  it('decodes the URL-safe base64 of a VAPID key', () => {
    expect([...base64UrlToBytes('-_8')]).toEqual([0xfb, 0xff])
    expect(base64UrlToBytes('BNcRdreALRFXTkOOUHK1EtK2wtaz5Ry4YfYCA_0QTpQtUbVlUls0VJXg7A8u-Ts1XbjhazAkj7I99e8QcYP7DkM')).toHaveLength(65)
  })
})

describe('isIos', () => {
  const nav = (userAgent: string, platform = '', maxTouchPoints = 0) =>
    ({ userAgent, platform, maxTouchPoints }) as Navigator

  it('spots iPhones and iPads, including iPads that say they are a Mac', () => {
    expect(isIos(nav('Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X)'))).toBe(true)
    expect(isIos(nav('Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)', 'MacIntel', 5))).toBe(true)
    expect(isIos(nav('Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)', 'MacIntel', 0))).toBe(false)
    expect(isIos(nav('Mozilla/5.0 (Linux; Android 14; Pixel 8)', 'Linux armv8l', 5))).toBe(false)
  })
})
