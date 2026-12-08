import { useTranslation } from 'react-i18next'
import { Navigate, useParams } from 'react-router-dom'
import { useTableSessionStore } from '@shared/store/tableSessionStore'

/**
 * Older links and the payment screens name only the order. Tracking needs the table session the
 * order was placed with, so send the guest to it, or tell them how to get one.
 */
export default function TrackingRedirect() {
  const { t } = useTranslation()
  const { orderId = '' } = useParams<{ orderId: string }>()
  const qrCode = useTableSessionStore((s) => s.qrCode)

  if (qrCode !== null) return <Navigate to={`/menu/${qrCode}/orders/${orderId}`} replace />

  return (
    <main id="main-content" className="mx-auto flex min-h-dvh max-w-md flex-col items-center justify-center gap-2 bg-light-bg px-6 text-center">
      <h1 className="text-20 font-bold text-light-text">{t('tracking.noTable.title')}</h1>
      <p className="text-15 text-light-text-muted">{t('tracking.noTable.body')}</p>
    </main>
  )
}
