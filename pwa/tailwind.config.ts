import type { Config } from 'tailwindcss'
import forms from '@tailwindcss/forms'
import { tokenTheme, touchTargets } from './src/shared/styles/tokens.tailwind'

export default {
  content: ['./index.html', './src/**/*.{ts,tsx}'],
  theme: {
    extend: {
      ...tokenTheme,
      minHeight: touchTargets,
      minWidth:  touchTargets,
      height:    touchTargets,
      width:     touchTargets,
      screens: {
        sm: '640px',
        md: '768px',
      },
    },
  },
  plugins: [forms],
} satisfies Config
