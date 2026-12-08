import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { registerSW } from 'virtual:pwa-register'
import { configureApiClient } from '@shared/api/axios'
import { useAuthStore } from '@shared/store/authStore'
import { prefetchTableMenu } from '@features/menu/api/tableMenuQueries'
import App from './App'
import { queryClient } from './queryClient'
import '@fontsource/inter/latin-400.css'
import '@fontsource/inter/latin-500.css'
import '@fontsource/inter/latin-600.css'
import '@fontsource/inter/latin-700.css'
import '@fontsource/jetbrains-mono/latin-500.css'
import '@fontsource/jetbrains-mono/latin-600.css'
import '@fontsource/jetbrains-mono/latin-700.css'
import '../shared/styles/globals.css'
import i18n from './i18n'

configureApiClient({
  getToken:        () => useAuthStore.getState().accessToken,
  getRefreshToken: () => useAuthStore.getState().refreshToken,
  setTokens:       (access, refresh) => useAuthStore.getState().setTokens(access, refresh),
  onAuthFailed:    () => {
    useAuthStore.getState().logout()
    window.location.href = '/'
  },
})

registerSW({ immediate: true })

prefetchTableMenu(queryClient, i18n.resolvedLanguage ?? 'es')

const rootEl = document.getElementById('root')
if (rootEl === null) throw new Error('Root element not found')

createRoot(rootEl).render(
  <StrictMode>
    <App />
  </StrictMode>,
)
