export const API_BASE_URL: string = import.meta.env.VITE_API_URL ?? '/api'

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
