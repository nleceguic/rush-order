import { useTranslation } from 'react-i18next'
import { focusVisible } from '@shared/components/focus'
import { usePushNotifications } from '../hooks/usePushNotifications'

/** "Tell me when it's ready": a switch when web push can work here, otherwise why it cannot. */
export function PushToggle({ orderId }: { orderId: string }) {
  const { t } = useTranslation()
  const { availability, enabled, busy, failed, toggle, retry } = usePushNotifications(orderId)

  if (availability !== 'ready' && availability !== 'checking') {
    const message = availability === 'ios-install' ? 'iosInstall' : availability
    return (
      <div className="flex flex-col gap-2 rounded-2xl border border-light-border bg-light-surface px-4 py-3.5">
        <span className="text-15 font-semibold">{t('tracking.push.title')}</span>
        <p className="text-13 leading-[1.4] text-light-text-muted">{t(`tracking.push.${message}`)}</p>
        {availability === 'error' && (
          <button
            type="button"
            onClick={retry}
            className={`min-h-touch self-start text-14 font-semibold text-ember-text underline ${focusVisible}`}
          >
            {t('tracking.push.retry')}
          </button>
        )}
      </div>
    )
  }

  return (
    <div className="flex flex-col gap-2">
      <button
        type="button"
        role="switch"
        aria-checked={enabled}
        aria-busy={busy || undefined}
        disabled={availability === 'checking' || busy}
        onClick={() => { void toggle() }}
        className={[
          'flex items-center gap-3 rounded-2xl border border-light-border bg-light-surface px-4 py-3.5 text-left',
          'disabled:cursor-wait',
          focusVisible,
        ].join(' ')}
      >
        <span className="flex flex-1 flex-col gap-0.5">
          <span className="text-15 font-semibold">{t('tracking.push.title')}</span>
          <span className="text-13 text-light-text-muted">{t('tracking.push.body')}</span>
        </span>
        <span
          aria-hidden="true"
          className={`relative h-7 w-12 flex-none rounded-pill transition-colors motion-reduce:transition-none ${enabled ? 'bg-ember' : 'bg-light-border-strong'}`}
        >
          <span
            className={`absolute top-[3px] h-[22px] w-[22px] rounded-pill bg-light-surface transition-[left] motion-reduce:transition-none ${enabled ? 'left-[23px]' : 'left-[3px]'}`}
          />
        </span>
      </button>
      {failed && <p role="alert" className="text-13 text-state-late-fg">{t('tracking.push.failed')}</p>}
    </div>
  )
}
