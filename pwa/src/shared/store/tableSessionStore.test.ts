import { describe, expect, it } from 'vitest'
import { localExpiry } from './tableSessionStore'

const encode = (value: object) => btoa(JSON.stringify(value)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '')
const token = (claims: object) => `${encode({ alg: 'RS256' })}.${encode(claims)}.signature`

describe('localExpiry', () => {
  it('counts the token lifetime on this device clock, whatever the server clock says', () => {
    const now = Date.parse('2026-12-11T20:10:00Z')
    // Issued at 20:00 server time for 60 minutes; the phone is ten minutes ahead.
    const issued = Date.parse('2026-12-11T20:00:00Z') / 1000

    expect(localExpiry(token({ nbf: issued, exp: issued + 3600 }), '2026-12-11T21:00:00Z', now))
      .toBe('2026-12-11T21:10:00.000Z')
  })

  it('falls back on the server time when the token cannot be read', () => {
    expect(localExpiry('not-a-token', '2026-12-11T21:00:00Z')).toBe('2026-12-11T21:00:00Z')
    expect(localExpiry(token({ sub: 'x' }), '2026-12-11T21:00:00Z')).toBe('2026-12-11T21:00:00Z')
  })
})
