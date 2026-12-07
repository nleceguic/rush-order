import { useTranslation } from 'react-i18next'
import { focusVisible } from '@shared/components/focus'

const LANGUAGES = ['es', 'ca', 'en', 'fr'] as const

// Each language is named in itself, so a guest can find theirs whatever the screen is showing.
const NAMES: Record<(typeof LANGUAGES)[number], string> = {
  es: 'Español', ca: 'Català', en: 'English', fr: 'Français',
}

// The language detector caches the choice in localStorage, so it holds on the next visit.
export function LanguageSwitcher() {
  const { t, i18n } = useTranslation()
  const current = i18n.resolvedLanguage

  return (
    <div role="group" aria-label={t('landing.language')} className="flex gap-0.5 rounded-lg bg-light-inverse-raised p-[3px]">
      {LANGUAGES.map((lng) => {
        const on = current === lng
        return (
          <button
            key={lng}
            type="button"
            lang={lng}
            aria-label={NAMES[lng]}
            aria-pressed={on}
            onClick={() => { void i18n.changeLanguage(lng) }}
            className={[
              'h-touch min-w-10 rounded-[9px] text-13 font-semibold uppercase transition-colors',
              focusVisible,
              on ? 'bg-light-inverse-text text-light-inverse' : 'bg-transparent text-light-inverse-text-muted',
            ].join(' ')}
          >
            {lng}
          </button>
        )
      })}
    </div>
  )
}
