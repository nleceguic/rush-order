export const API_BASE_URL: string = import.meta.env.VITE_API_URL ?? '/api'

// SignalR hubs live beside the REST API under /ws, not under /api.
export function hubUrl(path: string): string {
  return `${API_BASE_URL.replace(/\/api\/?$/, '')}${path}`
}
