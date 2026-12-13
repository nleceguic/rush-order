import { useTranslation } from 'react-i18next'

/** A quiet line above every screen of the public demo, so nobody takes its data for real. */
export function DemoBanner({ demo }: { demo: boolean }) {
  const { t } = useTranslation()
  if (!demo) return null
  return (
    <p className="bg-light-inverse px-4 py-1.5 text-center text-12 text-light-inverse-text-secondary">
      {t('demo.banner')}
    </p>
  )
}
