import { useTranslation } from 'react-i18next'
import { QrCode } from 'lucide-react'

// A regenerated or unknown code cannot be resumed from here: only the sticker on the table works.
export function InvalidQrScreen() {
  const { t } = useTranslation()
  return (
    <main
      id="main-content"
      aria-live="polite"
      className="mx-auto flex min-h-dvh max-w-md flex-col items-center justify-center gap-6 bg-light-bg px-6 text-center text-light-text"
    >
      <span className="flex h-16 w-16 items-center justify-center rounded-pill bg-ember-tint text-ember-tint-on">
        <QrCode aria-hidden="true" className="h-8 w-8" />
      </span>
      <div className="flex flex-col gap-2">
        <h1 className="text-24 font-bold tracking-tight">{t('landing.invalidQr.title')}</h1>
        <p className="text-15 leading-body text-light-text-muted">{t('landing.invalidQr.body')}</p>
      </div>
    </main>
  )
}
