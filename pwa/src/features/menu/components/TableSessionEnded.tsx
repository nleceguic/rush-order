import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Button } from '@shared/components/Button'
import { renewTableSession } from '@shared/api/tableSession'
import type { TableSessionEndReason } from '@shared/store/tableSessionStore'

interface TableSessionEndedProps {
  // An invalid code has its own screen: there is nothing to resume.
  reason: Exclude<TableSessionEndReason, 'invalidQr'>
}

export function TableSessionEnded({ reason }: TableSessionEndedProps) {
  const { t } = useTranslation()
  const [resuming, setResuming] = useState(false)

  // Resuming asks for a session with the code this page was opened with, which is what scanning
  // the same sticker does.
  const resume = () => {
    setResuming(true)
    renewTableSession()
      .catch(() => undefined)
      .finally(() => setResuming(false))
  }

  return (
    <main
      id="main-content"
      aria-live="polite"
      className="min-h-screen bg-light-bg flex flex-col items-center justify-center gap-6 px-6 text-center"
    >
      <svg className="h-12 w-12 text-light-text" viewBox="0 0 24 24" fill="none" stroke="currentColor" aria-hidden="true">
        <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2}
          d="M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h2v2h-2zM18 18h2v2h-2zM14 18h2M18 14h2"
        />
      </svg>
      <div className="flex flex-col gap-2 max-w-sm">
        <h1 className="text-xl font-semibold text-light-text">{t('tableSession.endedTitle')}</h1>
        <p className="text-base text-light-text-muted">{t(`tableSession.${reason}`)}</p>
        <p className="text-sm text-light-text-muted">{t('tableSession.cartKept')}</p>
      </div>
      <Button
        size={56}
        loading={resuming}
        onClick={resume}
        className="w-full max-w-sm"
      >
        {t('tableSession.resume')}
      </Button>
    </main>
  )
}
