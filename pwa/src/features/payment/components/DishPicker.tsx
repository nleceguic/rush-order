import { Check } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { focusVisible } from '@shared/components/focus'
import { StatusDot } from '@shared/components/StatusDot'
import { formatCurrency } from '@shared/utils/format'
import type { BillLine } from '../api'

interface DishPickerProps {
  lines:    BillLine[]
  picked:   ReadonlySet<string>
  onToggle: (orderItemId: string) => void
}

/** Dishes of the bill to tick. What another guest has paid or is paying shows as such and cannot be ticked. */
export function DishPicker({ lines, picked, onToggle }: DishPickerProps) {
  const { t } = useTranslation()
  return (
    <ul aria-label={t('bill.items.label')} className="rounded-2xl border border-light-border bg-light-surface px-4 py-1">
      {lines.map((line) => {
        const taken = line.state !== 'Unpaid'
        const on = !taken && picked.has(line.orderItemId)
        const name = line.quantity > 1 ? `${line.name} ×${line.quantity}` : line.name
        return (
          <li key={line.orderItemId} className="border-b border-light-divider last:border-b-0">
            <button
              type="button"
              role="checkbox"
              aria-checked={on}
              aria-disabled={taken}
              onClick={() => { if (!taken) onToggle(line.orderItemId) }}
              className={[
                'flex min-h-[52px] w-full items-center gap-3 py-2 text-left text-light-text',
                taken ? 'cursor-not-allowed' : 'cursor-pointer',
                focusVisible,
              ].join(' ')}
            >
              <span
                aria-hidden="true"
                className={[
                  'flex h-[22px] w-[22px] flex-none items-center justify-center rounded-[6px]',
                  on ? 'bg-ember text-on-ember' : taken ? 'bg-light-divider text-light-text-faint' : 'border-2 border-light-border-strong',
                ].join(' ')}
              >
                {(on || line.state === 'Paid') && <Check className="h-3.5 w-3.5" strokeWidth={3} />}
              </span>
              <span className="flex min-w-0 flex-1 flex-col">
                <span className={['text-15', taken ? 'text-light-text-muted' : ''].join(' ')}>{name}</span>
                {line.modifiers.length > 0 && (
                  <span className="truncate text-13 text-light-text-muted">{line.modifiers.join(' · ')}</span>
                )}
                {taken && (
                  <StatusDot
                    status={line.state === 'Paid' ? 'served' : 'cooking'}
                    label={line.state === 'Paid' ? t('bill.items.paid') : t('bill.items.reserved')}
                    className="mt-1 self-start"
                  />
                )}
              </span>
              <span className={['text-15 font-semibold tabular-nums', taken ? 'text-light-text-muted line-through' : ''].join(' ')}>
                {formatCurrency(line.lineTotal)}
              </span>
            </button>
          </li>
        )
      })}
    </ul>
  )
}
