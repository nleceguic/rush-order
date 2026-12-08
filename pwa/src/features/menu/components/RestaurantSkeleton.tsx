import type { CSSProperties } from 'react'
import { useTranslation } from 'react-i18next'

function Pulse({ className = '', style }: { className?: string; style?: CSSProperties }) {
  return <div className={`animate-pulse bg-light-divider ${className}`} style={style} />
}

/** Same layout as the menu, so nothing jumps when it arrives. A screen reader hears it is loading. */
export function RestaurantSkeleton() {
  const { t } = useTranslation()
  return (
    <div role="status" aria-busy="true" aria-label={t('common.loading')} className="mx-auto min-h-dvh max-w-md bg-light-bg">
      <div className="flex flex-col gap-3.5 border-b border-light-border px-4 pt-4 pb-3">
        <div className="flex items-center gap-2.5">
          <Pulse className="h-touch w-touch rounded-pill" />
          <div className="flex flex-1 flex-col gap-1.5">
            <Pulse className="h-4 w-40 rounded-sm" />
            <Pulse className="h-3 w-20 rounded-sm" />
          </div>
        </div>
        <div className="flex gap-2 overflow-hidden">
          {[88, 104, 80, 88].map((w, i) => (
            <Pulse key={i} className="h-touch flex-none rounded-pill" style={{ width: w }} />
          ))}
        </div>
      </div>
      <div className="flex flex-col gap-3 p-4">
        {Array.from({ length: 4 }).map((_, i) => (
          <div key={i} className="flex gap-3 rounded-2xl border border-light-border bg-light-surface p-3">
            <Pulse className="h-24 w-24 flex-none rounded-xl" />
            <div className="flex flex-1 flex-col gap-2 pt-1">
              <Pulse className="h-4 w-3/4 rounded-sm" />
              <Pulse className="h-3 w-full rounded-sm" />
              <Pulse className="h-3 w-2/3 rounded-sm" />
            </div>
          </div>
        ))}
      </div>
    </div>
  )
}
