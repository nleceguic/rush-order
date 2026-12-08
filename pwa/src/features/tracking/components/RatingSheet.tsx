import { useState } from 'react'
import { Star } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { apiClient } from '@shared/api/axios'
import { ENDPOINTS } from '@shared/api/endpoints'
import { Button } from '@shared/components/Button'
import { Sheet } from '@shared/components/Sheet'
import { focusVisible } from '@shared/components/focus'

type Aspect = 'food' | 'speed' | 'service'
const ASPECTS: Aspect[] = ['food', 'speed', 'service']

function Stars({ label, value, onChange }: { label: string; value: number; onChange: (v: number) => void }) {
  const { t } = useTranslation()
  return (
    <div className="flex items-center justify-between gap-3">
      <span id={`rating-${label}`} className="text-15">{label}</span>
      <div role="radiogroup" aria-labelledby={`rating-${label}`} className="flex">
        {[1, 2, 3, 4, 5].map((n) => (
          <button
            key={n}
            type="button"
            role="radio"
            aria-checked={value === n}
            aria-label={t('tracking.rating.star', { count: n })}
            onClick={() => onChange(n)}
            className={`flex h-touch w-touch items-center justify-center rounded-md ${focusVisible}`}
          >
            <Star
              aria-hidden="true"
              className={`h-6 w-6 ${n <= value ? 'fill-ember text-ember' : 'text-light-border-strong'}`}
            />
          </button>
        ))}
      </div>
    </div>
  )
}

interface RatingSheetProps {
  orderId: string
  open:    boolean
  onClose: () => void
}

/** Asks how it went, once the food is on the table. */
export function RatingSheet({ orderId, open, onClose }: RatingSheetProps) {
  const { t } = useTranslation()
  const [scores, setScores]   = useState<Record<Aspect, number>>({ food: 0, speed: 0, service: 0 })
  const [comment, setComment] = useState('')
  const [sending, setSending] = useState(false)
  const [sent, setSent]       = useState(false)
  const [failed, setFailed]   = useState(false)

  const complete = ASPECTS.every((a) => scores[a] > 0)

  const send = async () => {
    if (!complete || sending) return
    setSending(true)
    setFailed(false)
    try {
      await apiClient.post(ENDPOINTS.tracking.rating(orderId), {
        ...scores,
        ...(comment.trim().length > 0 ? { comment: comment.trim() } : {}),
      })
      setSent(true)
      setTimeout(onClose, 2_000)
    } catch {
      setFailed(true)
    } finally {
      setSending(false)
    }
  }

  return (
    <Sheet
      open={open}
      onOpenChange={(next) => { if (!next) onClose() }}
      title={sent ? t('tracking.rating.thanks') : t('tracking.rating.title')}
      description={sent ? t('tracking.rating.thanksBody') : t('tracking.rating.hint')}
      footer={sent ? undefined : (
        <div className="flex gap-3">
          <Button variant="secondary" size={56} onClick={onClose} className="flex-1">
            {t('tracking.rating.skip')}
          </Button>
          <Button size={56} disabled={!complete} loading={sending} onClick={() => { void send() }} className="flex-[2]">
            {t('tracking.rating.send')}
          </Button>
        </div>
      )}
    >
      {!sent && (
        <div className="flex flex-col gap-3 pb-2">
          {ASPECTS.map((a) => (
            <Stars
              key={a}
              label={t(`tracking.rating.${a}`)}
              value={scores[a]}
              onChange={(v) => setScores((s) => ({ ...s, [a]: v }))}
            />
          ))}
          <label className="flex flex-col gap-1.5 text-14 text-light-text-muted">
            {t('tracking.rating.comment')}
            <textarea
              value={comment}
              onChange={(e) => setComment(e.target.value)}
              maxLength={300}
              rows={3}
              className={`resize-none rounded-md border border-light-border bg-light-surface p-3 text-15 text-light-text ${focusVisible}`}
            />
          </label>
          {failed && <p role="alert" className="text-13 text-state-late-fg">{t('tracking.rating.failed')}</p>}
        </div>
      )}
    </Sheet>
  )
}
