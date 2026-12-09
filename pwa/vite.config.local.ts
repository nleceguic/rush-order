// Local dev server for testing on the phone over Tailscale. Not committed (.git/info/exclude).
import { defineConfig, mergeConfig, type ConfigEnv } from 'vite'
import base from './vite.config'

export default defineConfig((env: ConfigEnv) =>
  mergeConfig(typeof base === 'function' ? base(env) : base, {
    server: {
      host:         '100.111.231.114',
      port:         5173,
      strictPort:   true,
      allowedHosts: ['vmi3644992.tail7bd8ce.ts.net', 'vmi3644992'],
      proxy: {
        '/api':  { target: 'http://127.0.0.1:5143', changeOrigin: true },
        '/hubs': { target: 'http://127.0.0.1:5143', changeOrigin: true, ws: true },
        '/ws':   { target: 'http://127.0.0.1:5143', changeOrigin: true, ws: true },
      },
    },
  }),
)
