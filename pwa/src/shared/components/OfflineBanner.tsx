import { useTranslation } from 'react-i18next'
import { WifiOff } from 'lucide-react'
import { useOnlineStatus } from '@shared/hooks/useOnlineStatus'

/**
 * Says the phone has no network while the guest keeps reading the saved menu. The status region
 * is always there, so a screen reader announces the notice the moment it appears.
 */
export function OfflineBanner() {
  const { t } = useTranslation()
  const online = useOnlineStatus()
  return (
    <div role="status" className="mx-auto max-w-md">
      {!online && (
        <p className="flex items-start gap-2.5 bg-light-inverse px-4 py-2.5 text-13 leading-snug text-light-inverse-text">
          <WifiOff aria-hidden="true" className="mt-px h-4 w-4 flex-none text-ember" />
          <span>
            <strong className="font-semibold">{t('offline.title')}.</strong> {t('offline.desc')}
          </span>
        </p>
      )}
    </div>
  )
}
