import { useTranslation } from 'react-i18next'
import { Button } from '@shared/components/Button'
import { Spinner } from '@shared/components/Spinner'
import { LanguageSwitcher } from '@features/menu/components/LanguageSwitcher'
import { useDemoInfo, type DemoTable } from './api'

function TableCard({ table }: { table: DemoTable }) {
  const { t } = useTranslation()
  // The QR leads where the link does: on the phone itself, the link is the only way in.
  const path = new URL(table.menuUrl).pathname
  return (
    <li className="flex flex-col items-center gap-3 rounded-xl border border-light-border bg-light-surface p-5">
      <h2 className="text-16 font-semibold">{table.name}</h2>
      <img
        src={`data:image/png;base64,${table.qrPngBase64}`}
        alt={t('demo.page.qrAlt', { table: table.name })}
        width={200}
        height={200}
        className="h-[200px] w-[200px] [image-rendering:pixelated]"
      />
      <a
        href={path}
        className="inline-flex min-h-touch items-center justify-center rounded-md px-4 text-14 font-semibold text-light-text underline underline-offset-4"
      >
        {t('demo.page.open', { table: table.name })}
      </a>
    </li>
  )
}

export default function DemoPage() {
  const { t } = useTranslation()
  const demo = useDemoInfo()

  return (
    <div className="mx-auto flex min-h-dvh max-w-md flex-col bg-light-bg text-light-text">
      <header className="flex flex-col gap-4 bg-light-inverse px-6 pt-6 pb-8 text-light-inverse-text">
        <div className="flex justify-end">
          <LanguageSwitcher />
        </div>
        <h1 className="text-28 leading-tight font-bold tracking-tight">{t('demo.page.title')}</h1>
        <p className="text-14 text-light-inverse-text-secondary">{t('demo.page.intro')}</p>
      </header>

      <main className="flex flex-col gap-6 px-6 py-6">
        <ol className="flex list-decimal flex-col gap-2 pl-5 text-14 leading-snug">
          <li>{t('demo.page.step1')}</li>
          <li>{t('demo.page.step2')}</li>
          <li>{t('demo.page.step3')}</li>
        </ol>

        {demo.isPending && (
          <div className="flex justify-center py-10">
            <Spinner size="lg" />
          </div>
        )}

        {demo.isError && (
          <div role="alert" className="flex flex-col items-start gap-3 rounded-xl bg-light-danger-tint p-4 text-14">
            <p>{t('demo.page.error')}</p>
            <Button variant="secondary" onClick={() => void demo.refetch()} loading={demo.isFetching}>
              {t('demo.page.retry')}
            </Button>
          </div>
        )}

        {demo.isSuccess && (
          <>
            <ul className="flex flex-col gap-4">
              {demo.data.tables.map((table) => <TableCard key={table.menuUrl} table={table} />)}
            </ul>
            <p className="text-13 text-light-text-muted">
              {t('demo.page.payment')}
            </p>
            <p className="text-13 text-light-text-muted">
              {t('demo.page.reset', { time: demo.data.resetTime })}
            </p>
          </>
        )}
      </main>
    </div>
  )
}
