/// <reference types="vite/client" />
/// <reference types="vite-plugin-pwa/client" />

interface ImportMetaEnv {
  readonly VITE_RESTAURANT_ID: string | undefined
}

interface ImportMeta {
  readonly env: ImportMetaEnv
}
