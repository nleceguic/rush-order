import { QueryClient } from '@tanstack/react-query'

export const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      // Ask even when the browser says it is offline: the service worker answers the menu from
      // its cache. A request that fails offline is not retried, so the screen shows its error
      // state with a retry instead of waiting paused for a network that may not come back.
      networkMode:          'offlineFirst',
      retry:                (failures) => navigator.onLine && failures < 1,
      staleTime:            30_000,
      refetchOnWindowFocus: false,
    },
    // An action taken offline fails at once and says so, rather than hanging until the network returns.
    mutations: { networkMode: 'always' },
  },
})
