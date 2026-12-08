import { Minus, Plus } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { IconButton } from '@shared/components/IconButton'
import { MAX_PEOPLE, MIN_PEOPLE } from '../utils/split'

interface PeoplePickerProps {
  people:   number
  onChange: (people: number) => void
  /** Once someone has paid a share, the number of people is fixed for the whole table. */
  locked:   boolean
}

export function PeoplePicker({ people, onChange, locked }: PeoplePickerProps) {
  const { t } = useTranslation()
  return (
    <div className="flex items-center gap-3 rounded-2xl border border-light-border bg-light-surface p-4">
      <span id="bill-people" className="flex-1 text-15 font-semibold">{t('bill.people.title')}</span>
      <IconButton
        aria-label={t('bill.people.fewer')}
        disabled={locked || people <= MIN_PEOPLE}
        onClick={() => onChange(people - 1)}
        className="rounded-pill border-light-border-strong disabled:opacity-40"
      >
        <Minus aria-hidden="true" className="h-5 w-5" />
      </IconButton>
      <output aria-labelledby="bill-people" aria-live="polite" className="w-6 text-center text-18 font-bold tabular-nums">
        {people}
      </output>
      <IconButton
        aria-label={t('bill.people.more')}
        disabled={locked || people >= MAX_PEOPLE}
        onClick={() => onChange(people + 1)}
        className="rounded-pill border-light-border-strong disabled:opacity-40"
      >
        <Plus aria-hidden="true" className="h-5 w-5" />
      </IconButton>
    </div>
  )
}
