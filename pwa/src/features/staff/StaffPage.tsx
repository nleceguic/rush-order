import { useTranslation } from 'react-i18next'
import { focusVisible } from '@shared/components/focus'
import { DESKTOP_DOWNLOADS } from './api'
import { StaffScreen } from './StaffScreen'

const LINK = `inline-flex items-center justify-center text-center font-semibold ${focusVisible}`

export default function StaffPage() {
  const { t } = useTranslation()
  return (
    <StaffScreen title={t('staff.title')} intro={t('staff.intro')}>
      <ol className="flex list-decimal flex-col gap-2 pl-5 text-14 leading-snug">
        <li>{t('staff.step1')}</li>
        <li>{t('staff.step2')}</li>
        <li>{t('staff.step3')}</li>
      </ol>
      <div className="flex flex-col gap-3">
        <a href={DESKTOP_DOWNLOADS.windows} className={`${LINK} min-h-touch-large rounded-xl bg-ember px-6 text-16 text-on-ember hover:brightness-95`}>
          {t('staff.windows')}
        </a>
        <a href={DESKTOP_DOWNLOADS.linux} className={`${LINK} min-h-touch-large rounded-xl border border-light-border-strong bg-light-surface px-6 text-16 hover:bg-light-bg`}>
          {t('staff.linux')}
        </a>
        <a href={DESKTOP_DOWNLOADS.release} className={`${LINK} min-h-touch rounded-md text-14 underline underline-offset-4`}>
          {t('staff.release')}
        </a>
      </div>
      <p className="text-13 text-light-text-muted">{t('staff.guest')}</p>
    </StaffScreen>
  )
}
