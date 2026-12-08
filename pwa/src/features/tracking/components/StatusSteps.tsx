import { Check } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { STEPS, type Step } from '../utils/status'
import { formatTime } from '../utils/time'

interface StatusStepsProps {
  /** Null once the order was cancelled: nothing is current. */
  step:  Step | null
  times: Partial<Record<Step, string>>
}

/** Received · In the kitchen · Ready · At your table, with the time each one happened. */
export function StatusSteps({ step, times }: StatusStepsProps) {
  const { t } = useTranslation()
  const current = step === null ? -1 : STEPS.indexOf(step)
  const last = STEPS.length - 1

  return (
    <ol className="rounded-2xl border border-light-border bg-light-surface px-4 py-1">
      {STEPS.map((s, i) => {
        // The last step has nothing after it: once reached, it is done.
        const done = i < current || (i === last && current === last)
        const now  = i === current && !done
        const state = done ? 'done' : now ? 'now' : 'next'
        const time = times[s]

        return (
          <li
            key={s}
            aria-current={i === current ? 'step' : undefined}
            className="flex items-center gap-3.5 border-b border-light-divider py-3 last:border-b-0"
          >
            <span
              aria-hidden="true"
              className={[
                'flex h-7 w-7 flex-none items-center justify-center rounded-pill text-13 font-bold',
                done ? 'bg-tag-vegan-bg text-tag-vegan-fg' : now ? 'bg-ember text-on-ember' : 'bg-light-divider text-light-text-faint',
              ].join(' ')}
            >
              {done ? <Check className="h-4 w-4" strokeWidth={3} /> : i + 1}
            </span>
            <span className={`flex-1 text-15 ${now ? 'font-bold' : 'font-medium'} ${state === 'next' ? 'text-light-text-muted' : 'text-light-text'}`}>
              {t(`tracking.steps.${s}`)}
              <span className="sr-only">, {t(`tracking.stepState.${state}`)}</span>
            </span>
            <span className="text-13 text-light-text-muted tabular-nums">
              {time !== undefined && (done || now) ? formatTime(time) : <span aria-hidden="true">—</span>}
            </span>
          </li>
        )
      })}
    </ol>
  )
}
