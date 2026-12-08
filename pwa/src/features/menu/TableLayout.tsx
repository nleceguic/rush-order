import { useCallback } from 'react'
import { useTranslation } from 'react-i18next'
import { Outlet, useMatch, useOutletContext, useParams } from 'react-router-dom'
import { useQRMenu } from './hooks/useQRMenu'
import { useQRSession } from '@features/cart/hooks/useQRSession'
import { InvalidQrScreen } from './components/InvalidQrScreen'
import { ConnectionErrorScreen } from './components/ConnectionErrorScreen'
import { TableSessionEnded } from './components/TableSessionEnded'
import { toast } from '@shared/components/Toast'
import { OfflineBanner } from '@shared/components/OfflineBanner'
import type { QRData } from './types'

export interface TableContext {
  qrToken: string
  // Undefined while the QR code is being resolved; the pages show their own skeleton.
  qr:      QRData | undefined
}

// eslint-disable-next-line react-refresh/only-export-components -- route context accessor
export function useTableContext() {
  return useOutletContext<TableContext>()
}

/**
 * Everything under /menu/:qrToken shares one resolved QR code and one table session, so the
 * welcome screen and the menu do not open a session each and the error states live in one place.
 */
export default function TableLayout() {
  const { qrToken = '' } = useParams<{ qrToken: string }>()
  const { t } = useTranslation()
  const { data, error, refetch, isRefetching } = useQRMenu(qrToken)

  const handleWarning = useCallback(() => {
    toast.warning(t('tableSession.warning'))
  }, [t])

  const following = useMatch('/menu/:qrToken/orders/:orderId') !== null

  const sessionEndedBy = useQRSession({
    qrCode:           qrToken,
    sessionToken:     data?.sessionToken,
    sessionExpiresAt: data?.sessionExpiresAt,
    onWarning:        handleWarning,
    keepAlive:        following,
  })

  const status = error?.response?.status
  if ((status !== undefined && status >= 400 && status < 500 && status !== 429) || sessionEndedBy === 'invalidQr') {
    return <InvalidQrScreen />
  }
  if (sessionEndedBy !== null) return <TableSessionEnded reason={sessionEndedBy} />
  if (error !== null && data === undefined) {
    return <ConnectionErrorScreen retrying={isRefetching} onRetry={() => { void refetch() }} />
  }

  return (
    <>
      <OfflineBanner />
      <Outlet context={{ qrToken, qr: data } satisfies TableContext} />
    </>
  )
}
