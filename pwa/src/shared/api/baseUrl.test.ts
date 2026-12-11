import { afterEach, describe, expect, it, vi } from 'vitest'

async function load(apiUrl?: string) {
  vi.resetModules()
  if (apiUrl !== undefined) vi.stubEnv('VITE_API_URL', apiUrl)
  return import('./baseUrl')
}

describe('mediaUrl', () => {
  afterEach(() => { vi.unstubAllEnvs() })

  it('looks for uploaded photos on the API, wherever it lives', async () => {
    const path = '/api/v1/media/t1/a.jpg'
    expect((await load('https://api.example.com/api')).mediaUrl(path)).toBe(`https://api.example.com${path}`)
    expect((await load('/api')).mediaUrl(path)).toBe(path)
  })

  it('leaves full addresses alone and treats an empty one as no photo', async () => {
    const { mediaUrl } = await load('https://api.example.com/api')
    expect(mediaUrl('https://cdn.example.com/a.jpg')).toBe('https://cdn.example.com/a.jpg')
    expect(mediaUrl('')).toBeUndefined()
    expect(mediaUrl(null)).toBeUndefined()
  })
})
