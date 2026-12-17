import js from '@eslint/js'
import globals from 'globals'
import reactHooks from 'eslint-plugin-react-hooks'
import reactRefresh from 'eslint-plugin-react-refresh'
import tseslint from 'typescript-eslint'

export default tseslint.config(
  // Only the TypeScript sources are linted; the plain scripts in public/ ship as they are.
  { ignores: ['dist', '**/*.{js,mjs,cjs}'] },
  {
    files: ['**/*.{ts,tsx}'],
    extends: [js.configs.recommended, ...tseslint.configs.recommended],
    languageOptions: {
      ecmaVersion: 2020,
      globals:     globals.browser,
    },
  },
  {
    // The React rules belong to the app. Playwright fixtures receive a `use` callback that the
    // hooks plugin would take for React's use().
    files: ['src/**/*.{ts,tsx}'],
    plugins: {
      'react-hooks':   reactHooks,
      'react-refresh': reactRefresh,
    },
    rules: {
      // The plugin's recommended set now adds the React Compiler rules; those are a review of
      // their own, so only the two classic hook rules apply.
      'react-hooks/rules-of-hooks':  'error',
      'react-hooks/exhaustive-deps': 'warn',
      'react-refresh/only-export-components': ['warn', { allowConstantExport: true }],
    },
  },
)
