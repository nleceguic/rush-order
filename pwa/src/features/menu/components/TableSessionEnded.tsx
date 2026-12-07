import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Button } from '@shared/components/Button'
import { renewTableSession } from '@shared/api/tableSession'
import type { TableSessionEndReason } from '@shared/store/tableSessionStore'

interface TableSessionEndedProps {
  reason: TableSessionEndReason
}

export function TableSessionEnded({ reason }: TableSessionEndedProps) {
  const { t } = useTranslation()
  const [resuming, setResuming] = useState(false)

  // Resuming asks for a session with the code this page was opened with, which is what scanning
  // the same sticker does. A regenerated code cannot be resumed: only the new sticker works.
  const canResume = reason !== 'invalidQr'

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
      className="min-h-screen bg-gray-50 flex flex-col items-center justify-center gap-6 px-6 text-center"
    >
      <svg className="h-12 w-12 text-light-text" viewBox="0 0 24 24" fill="none" stroke="currentColor" aria-hidden="true">
        <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2}
          d="M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h2v2h-2zM18 18h2v2h-2zM14 18h2M18 14h2"
        />
      </svg>
      <div className="flex flex-col gap-2 max-w-sm">
        <h1 className="text-xl font-semibold text-light-text">{t('tableSession.endedTitle')}</h1>
        <p className="text-base text-gray-600">{t(`tableSession.${reason}`)}</p>
        <p className="text-sm text-gray-500">{t('tableSession.cartKept')}</p>
      </div>
      {canResume && (
        <Button
          size="lg"
          loading={resuming}
          onClick={resume}
          className="w-full max-w-sm min-h-[56px]"
        >
          {t('tableSession.resume')}
        </Button>
      )}
    </main>
  )
}
