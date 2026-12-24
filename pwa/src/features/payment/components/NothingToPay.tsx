import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { Button } from '@shared/components/Button'
import { toast } from '@shared/components/Toast'
import { formatCurrency } from '@shared/utils/format'
import { billKey, closeEmptyBill, refusalCode } from '../api'
import { BillHeader } from './BillHeader'

interface Props {
  tableId:   string
  tableName: string
  rounds:    number
  onBack:    () => void
  onClosed:  () => void
}

/**
 * A bill whose rounds add up to nothing, after a full discount or free dishes. Stripe cannot charge
 * 0, so instead of paying the guest closes it, which ends it as staff would at the till.
 */
export function NothingToPay({ tableId, tableName, rounds, onBack, onClosed }: Props) {
  const { t } = useTranslation()
  const queryClient = useQueryClient()
  const close = useMutation({
    mutationFn: () => closeEmptyBill(tableId),
    onSuccess:  onClosed,
    onError:    (error) => {
      const reason = refusalCode(error)?.replace(/^bill\./, '')
      toast.error(t(reason === undefined ? 'bill.nothingToPay.failed' : [`bill.refused.${reason}`, 'bill.nothingToPay.failed']))
    },
    onSettled:  () => queryClient.invalidateQueries({ queryKey: billKey(tableId) }),
  })

  return (
    <div className="mx-auto flex min-h-dvh max-w-md flex-col bg-light-bg text-light-text">
      <main id="main-content" className="flex-1 pb-6">
        <BillHeader tableName={tableName} rounds={rounds} total={0} onBack={onBack} />
        <div className="flex flex-col gap-2 px-4">
          <h2 className="text-17 font-bold">{t('bill.nothingToPay.title', { total: formatCurrency(0) })}</h2>
          <p className="text-15 leading-body text-light-text-muted">{t('bill.nothingToPay.body')}</p>
        </div>
      </main>
      <footer className="sticky bottom-0 border-t border-light-border bg-light-bg px-4 pb-[max(1.375rem,env(safe-area-inset-bottom))] pt-3.5">
        <Button size={56} className="w-full" loading={close.isPending} onClick={() => close.mutate()}>
          {t('bill.nothingToPay.close')}
        </Button>
      </footer>
    </div>
  )
}
