import { useTranslation } from 'react-i18next'
import { usePwaInstall } from '@shared/hooks/usePwaInstall'
import { useAnalytics } from '@shared/hooks/useAnalytics'

export function PwaInstallBanner() {
  const { t }                         = useTranslation()
  const { canInstall, install, dismiss } = usePwaInstall()
  const { track }                     = useAnalytics()

  if (!canInstall) return null

  const handleInstall = async () => {
    await install()
    track('app_installed')
  }

  // A labelled region rather than role="banner": the page header is already the banner landmark.
  return (
    <section
      aria-label={t('pwa.installTitle')}
      className="fixed bottom-20 inset-x-4 z-40 flex items-center gap-3 rounded-2xl bg-light-inverse px-4 py-3 text-light-inverse-text shadow-2xl"
      style={{ animation: 'scale-in 0.3s ease' }}
    >
      <div className="flex h-10 w-10 flex-shrink-0 items-center justify-center rounded-xl bg-ember">
        <svg aria-hidden="true" className="h-6 w-6 text-on-ember" viewBox="0 0 24 24" fill="none" stroke="currentColor">
          <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2.5}
            d="M12 2L2 7l10 5 10-5-10-5zM2 17l10 5 10-5M2 12l10 5 10-5"
          />
        </svg>
      </div>

      <div className="min-w-0 flex-1">
        <p className="text-14 font-bold leading-tight">{t('pwa.installTitle')}</p>
        <p className="text-13 leading-tight text-light-inverse-text-muted">{t('pwa.installDesc')}</p>
      </div>

      <div className="flex flex-shrink-0 flex-col">
        <button
          type="button"
          onClick={() => { void handleInstall() }}
          className="min-h-touch rounded-lg bg-ember px-3 text-13 font-bold text-on-ember hover:brightness-95 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ember"
        >
          {t('pwa.install')}
        </button>
        <button
          type="button"
          onClick={dismiss}
          className="min-h-touch rounded-lg px-3 text-13 text-light-inverse-text-muted hover:text-light-inverse-text focus-visible:outline-2 focus-visible:outline-ember"
        >
          {t('pwa.later')}
        </button>
      </div>
    </section>
  )
}
