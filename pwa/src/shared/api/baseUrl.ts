// index.html carries the API address in a meta tag, so one build serves any domain: Vite writes
// VITE_API_URL there in development, and the production container writes its own at start.
function apiBaseUrlFromHtml(): string | undefined {
  if (typeof document === 'undefined') return undefined
  const content = document.querySelector('meta[name="api-base-url"]')?.getAttribute('content')
  return content === null || content === undefined || content === '' ? undefined : content
}

export const API_BASE_URL: string = apiBaseUrlFromHtml() ?? '/api'

const API_ORIGIN = API_BASE_URL.replace(/\/api\/?$/, '')

/** Photos uploaded to the API come as a path on it, which the browser would look for on this site. */
export function mediaUrl(url: string | null | undefined): string | undefined {
  if (url === null || url === undefined || url === '') return undefined
  return url.startsWith('/') ? `${API_ORIGIN}${url}` : url
}

// SignalR hubs live beside the REST API under /ws, not under /api.
export function hubUrl(path: string): string {
  return `${API_ORIGIN}${path}`
}

/** The API's own address, for pages the browser has to open on it rather than call. */
export function apiOrigin(): string {
  return API_ORIGIN === '' ? window.location.origin : API_ORIGIN
}
