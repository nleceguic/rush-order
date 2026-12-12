import { afterEach, describe, expect, it, vi } from 'vitest'

async function load(apiUrl?: string) {
  vi.resetModules()
  document.head.querySelector('meta[name="api-base-url"]')?.remove()
  if (apiUrl !== undefined) {
    const meta = document.createElement('meta')
    meta.name = 'api-base-url'
    meta.content = apiUrl
    document.head.append(meta)
  }
  return import('./baseUrl')
}

describe('API address', () => {
  afterEach(() => { document.head.querySelector('meta[name="api-base-url"]')?.remove() })

  it('comes from the page, so one build serves any domain', async () => {
    const { API_BASE_URL, hubUrl } = await load('https://api.example.com/api')
    expect(API_BASE_URL).toBe('https://api.example.com/api')
    expect(hubUrl('/ws/order-tracking')).toBe('https://api.example.com/ws/order-tracking')
  })

  it('falls back to this site when the page names none', async () => {
    const { API_BASE_URL, hubUrl } = await load()
    expect(API_BASE_URL).toBe('/api')
    expect(hubUrl('/ws/order-tracking')).toBe('/ws/order-tracking')
  })
})

describe('mediaUrl', () => {
  afterEach(() => { document.head.querySelector('meta[name="api-base-url"]')?.remove() })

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
