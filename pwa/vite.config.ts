import { defineConfig, type Plugin } from 'vite'
import { configDefaults } from 'vitest/config'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'
import { VitePWA } from 'vite-plugin-pwa'
import { visualizer } from 'rollup-plugin-visualizer'
import { resolve } from 'path'

export default defineConfig(({ mode }) => ({
  plugins: [
    react(),
    tailwindcss(),

    VitePWA({
      registerType:   'autoUpdate',
      manifestFilename: 'manifest.json',
      includeAssets: ['favicon.ico', 'favicon.svg', 'apple-touch-icon.png', 'icons/*.png', 'offline.html'],
      manifest: {
        name:             'Rush Order',
        short_name:       'Rush Order',
        description:      'Pide desde tu mesa',
        theme_color:      '#17181A',
        background_color: '#F5F5F3',
        display:          'standalone',
        orientation:      'portrait-primary',
        start_url:        '/',
        lang:             'es',
        categories:       ['food', 'lifestyle'],
        icons: [
          { src: '/icons/icon-192.png',          sizes: '192x192', type: 'image/png', purpose: 'any' },
          { src: '/icons/icon-512.png',          sizes: '512x512', type: 'image/png', purpose: 'any' },
          { src: '/icons/icon-512-maskable.png', sizes: '512x512', type: 'image/png', purpose: 'maskable' },
        ],
        shortcuts: [
          {
            name:       'Ver menú',
            url:        '/',
            icons: [{ src: '/icons/icon-192.png', sizes: '192x192', type: 'image/png' }],
          },
        ],
      },
      workbox: {
        // Pre-cache app shell
        globPatterns: ['**/*.{js,css,html,ico,png,svg,woff2}'],
        globIgnores:  ['**/node_modules/**', '**/stats.html'],

        // Offline fallback for navigation requests
        navigateFallback:          '/offline.html',
        navigateFallbackDenylist:  [/^\/api\//, /^\/hubs\//],

        runtimeCaching: [
          // Menu API — NetworkFirst: show live data, fallback to cached
          {
            urlPattern: /\/api\/v1\/menu\/public\/.*/i,
            handler:    'NetworkFirst',
            options: {
              cacheName:            'menu-api-cache',
              networkTimeoutSeconds: 3,
              expiration:           { maxEntries: 50, maxAgeSeconds: 60 * 60 * 24 },
              cacheableResponse:    { statuses: [0, 200] },
            },
          },
          // Product images — StaleWhileRevalidate: instant from cache, update in background
          {
            urlPattern: /\.(png|jpg|jpeg|webp|avif|svg)(\?.*)?$/i,
            handler:    'StaleWhileRevalidate',
            options: {
              cacheName:         'product-images-cache',
              expiration:        { maxEntries: 150, maxAgeSeconds: 60 * 60 * 24 * 7 },
              cacheableResponse: { statuses: [0, 200] },
            },
          },
          // Self-hosted fonts — CacheFirst (immutable)
          {
            urlPattern: /\.(woff|woff2|ttf|otf)(\?.*)?$/i,
            handler:    'CacheFirst',
            options: {
              cacheName:         'font-cache',
              expiration:        { maxEntries: 20, maxAgeSeconds: 60 * 60 * 24 * 365 },
              cacheableResponse: { statuses: [0, 200] },
            },
          },
        ],
      },
    }),

    // Bundle visualizer — generates dist/stats.html on every build
    visualizer({
      filename:   'dist/stats.html',
      gzipSize:   true,
      brotliSize: true,
      open:       mode === 'analyze',
    }) as Plugin,
  ],

  resolve: {
    alias: {
      '@app':      resolve(__dirname, 'src/app'),
      '@features': resolve(__dirname, 'src/features'),
      '@shared':   resolve(__dirname, 'src/shared'),
    },
  },

  build: {
    target:    'esnext',
    minify:    'esbuild',
    sourcemap: mode !== 'production',
    rollupOptions: {
      output: {
        // Fine-grained vendor splitting — keeps hot path chunks small
        manualChunks(id) {
          if (!id.includes('node_modules')) return undefined

          if (id.includes('react-dom'))       return 'vendor-react'
          if (id.includes('react-router'))    return 'vendor-router'
          if (id.includes('react') && !id.includes('@stripe')) return 'vendor-react'
          // zustand's React 18 subscription hook pulls in use-sync-external-store, which
          // needs a live reference to React — keep both in vendor-react so that reference
          // isn't split across a chunk boundary (see GUIA_DE_PRUEBAS.md §7.9, resuelto).
          if (id.includes('zustand') || id.includes('use-sync-external-store')) return 'vendor-react'
          if (id.includes('@tanstack'))       return 'vendor-query'
          if (id.includes('@stripe'))         return 'vendor-stripe'
          if (id.includes('@microsoft/signalr')) return 'vendor-signalr'
          if (id.includes('i18next') || id.includes('react-i18next')) return 'vendor-i18n'
          if (id.includes('canvas-confetti')) return 'vendor-misc'
          if (id.includes('axios'))           return 'vendor-misc'

          // Anything else is left to Rollup. Forcing it into one catch-all chunk made a cycle
          // with vendor-react once the bottom sheet shipped: Radix lands in vendor-react by
          // name while its helpers (aria-hidden, tslib) and vaul landed here, so one of the two
          // chunks ran before React existed.
          return undefined
        },
        // Deterministic chunk names for long-term caching
        chunkFileNames:  'assets/[name]-[hash].js',
        entryFileNames:  'assets/[name]-[hash].js',
        assetFileNames:  'assets/[name]-[hash][extname]',
      },
    },
  },

  server: {
    port: 5173,
    proxy: {
      '/api': {
        target:      'http://localhost:5143',
        changeOrigin: true,
      },
      '/hubs': {
        target:      'http://localhost:5143',
        changeOrigin: true,
        ws:           true,
      },
      '/ws': {
        target:      'http://localhost:5143',
        changeOrigin: true,
        ws:           true,
      },
    },
  },

  test: {
    globals:     true,
    environment: 'jsdom',
    setupFiles:  './src/app/test-setup.ts',
    // Playwright's E2E suite lives under tests/e2e — it has its own runner
    // and would otherwise be picked up by Vitest's default *.spec.ts glob.
    exclude:     [...configDefaults.exclude, 'tests/e2e/**'],
  },
}))
