import { ChevronLeft } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { IconButton } from '@shared/components/IconButton'
import { formatCurrency } from '@shared/utils/format'

interface BillHeaderProps {
  tableName: string
  rounds:    number
  total:     number
  onBack:    () => void
}

export function BillHeader({ tableName, rounds, total, onBack }: BillHeaderProps) {
  const { t } = useTranslation()
  return (
    <header className="flex items-center gap-3 p-4">
      <IconButton aria-label={t('bill.back')} onClick={onBack} className="rounded-pill">
        <ChevronLeft aria-hidden="true" className="h-5 w-5" />
      </IconButton>
      <div className="flex flex-col">
        <h1 className="text-20 font-bold">{t('bill.title')}</h1>
        <span className="text-13 tabular-nums text-light-text-muted">
          {t('bill.summary', { table: tableName, count: rounds, total: formatCurrency(total) })}
        </span>
      </div>
    </header>
  )
}
