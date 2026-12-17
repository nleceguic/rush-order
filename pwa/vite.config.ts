import { defineConfig, loadEnv, type Plugin } from 'vite'
import { configDefaults } from 'vitest/config'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'
import { VitePWA } from 'vite-plugin-pwa'
import { visualizer } from 'rollup-plugin-visualizer'
import { resolve } from 'path'

// The dev and preview servers proxy the API; end-to-end runs point it at their own instance.
const apiTarget = process.env.API_PROXY_TARGET ?? 'http://localhost:5143'

// public/early-menu.js asks for the menu before the app has loaded, so it reads the API
// address from index.html; it has to be the same one the app's client uses. Whether this is the
// public demo travels the same way.
function runtimeSettingsInHtml(apiBaseUrl: string, demoMode: string): Plugin {
  return {
    name:               'runtime-settings-in-html',
    transformIndexHtml: (html) => html.replace('%API_BASE_URL%', apiBaseUrl).replace('%DEMO_MODE%', demoMode),
  }
}

export default defineConfig(({ mode }) => ({
  plugins: [
    react(),
    runtimeSettingsInHtml(
      loadEnv(mode, process.cwd()).VITE_API_URL ?? '/api',
      loadEnv(mode, process.cwd()).VITE_DEMO_MODE ?? 'false',
    ),
    tailwindcss(),

    VitePWA({
      registerType:   'autoUpdate',
      manifestFilename: 'manifest.json',
      includeAssets: ['favicon.ico', 'favicon.svg', 'apple-touch-icon.png', 'icons/*.png'],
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
      // Our own service worker (src/sw.ts) so it can show the "order ready" web push.
      strategies:    'injectManifest',
      srcDir:        'src',
      filename:      'sw.ts',
      injectManifest: {
        globPatterns: ['**/*.{js,css,html,ico,png,svg,woff2}'],
        globIgnores:  ['**/node_modules/**', '**/stats.html'],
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
      '@app':      resolve(import.meta.dirname, 'src/app'),
      '@features': resolve(import.meta.dirname, 'src/features'),
      '@shared':   resolve(import.meta.dirname, 'src/shared'),
    },
  },

  build: {
    target:    'esnext',
    sourcemap: mode !== 'production',
    rollupOptions: {
      output: {
        // Fine-grained vendor splitting — keeps hot path chunks small
        manualChunks(id) {
          if (!id.includes('node_modules')) return undefined

          // React itself only, by package path. Matching any id with "react" in it also swept
          // in Radix, vaul and their helpers, which only the bottom sheets need, and every page
          // downloaded them before its first paint.
          if (/node_modules\/(react|react-dom|scheduler)\//.test(id)) return 'vendor-react'
          if (id.includes('react-router'))    return 'vendor-router'
          // zustand's React 18 subscription hook pulls in use-sync-external-store, which
          // needs a live reference to React — keep both in vendor-react so that reference
          // isn't split across a chunk boundary (see GUIA_DE_PRUEBAS.md §7.9, resuelto).
          if (id.includes('zustand') || id.includes('use-sync-external-store')) return 'vendor-react'
          if (id.includes('@tanstack'))       return 'vendor-query'
          if (id.includes('@stripe'))         return 'vendor-stripe'
          if (id.includes('@microsoft/signalr')) return 'vendor-signalr'
          if (id.includes('i18next') || id.includes('react-i18next')) return 'vendor-i18n'
          if (id.includes('axios'))           return 'vendor-misc'

          // Anything else is left to Rollup, so a library travels with the pages that use it.
          // Forcing the rest into one catch-all chunk once split Radix from its helpers
          // (aria-hidden, tslib) and vaul across two chunks that each needed the other, and one
          // of them ran before React existed.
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
        target:      apiTarget,
        changeOrigin: true,
      },
      '/hubs': {
        target:      apiTarget,
        changeOrigin: true,
        ws:           true,
      },
      '/ws': {
        target:      apiTarget,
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
