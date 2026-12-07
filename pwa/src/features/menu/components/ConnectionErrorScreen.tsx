import { useTranslation } from 'react-i18next'
import { WifiOff } from 'lucide-react'
import { Button } from '@shared/components/Button'

interface ConnectionErrorScreenProps {
  retrying: boolean
  onRetry:  () => void
}

export function ConnectionErrorScreen({ retrying, onRetry }: ConnectionErrorScreenProps) {
  const { t } = useTranslation()
  return (
    <main
      id="main-content"
      aria-live="polite"
      className="mx-auto flex min-h-dvh max-w-md flex-col items-center justify-center gap-6 bg-light-bg px-6 text-center text-light-text"
    >
      <span className="flex h-16 w-16 items-center justify-center rounded-pill bg-light-divider text-light-text-muted">
        <WifiOff aria-hidden="true" className="h-8 w-8" />
      </span>
      <div className="flex flex-col gap-2">
        <h1 className="text-24 font-bold tracking-tight">{t('landing.connectionError.title')}</h1>
        <p className="text-15 leading-body text-light-text-muted">{t('landing.connectionError.body')}</p>
      </div>
      <Button size={56} loading={retrying} onClick={onRetry} className="w-full">
        {t('action.retry')}
      </Button>
    </main>
  )
}
