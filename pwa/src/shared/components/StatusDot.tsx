export type Status =
  | 'new' | 'cooking' | 'ready' | 'served' | 'late'
  | 'free' | 'booked' | 'cleaning' | 'bill-requested'

const COLORS: Record<Status, { fg: string; bg: string }> = {
  new:              { fg: 'text-state-new-fg', bg: 'bg-state-new-bg' },
  cooking:          { fg: 'text-state-cooking-fg', bg: 'bg-state-cooking-bg' },
  ready:            { fg: 'text-state-ready-fg', bg: 'bg-state-ready-bg' },
  served:           { fg: 'text-state-served-fg', bg: 'bg-state-served-bg' },
  late:             { fg: 'text-state-late-fg', bg: 'bg-state-late-bg' },
  free:             { fg: 'text-state-free-fg', bg: 'bg-state-free-bg' },
  booked:           { fg: 'text-state-booked-fg', bg: 'bg-state-booked-bg' },
  cleaning:         { fg: 'text-state-cleaning-fg', bg: 'bg-state-cleaning-bg' },
  'bill-requested': { fg: 'text-state-bill-requested-fg', bg: 'bg-state-bill-requested-bg' },
}

interface StatusDotProps {
  status:     Status
  // A state is never told by colour alone, so the label is required.
  label:      string
  // `pill` carries its own dark background and reads on any surface; `plain` is for dark ones.
  variant?:   'pill' | 'plain'
  className?: string
}

export function StatusDot({ status, label, variant = 'pill', className = '' }: StatusDotProps) {
  const { fg, bg } = COLORS[status]
  return (
    <span
      data-status={status}
      className={[
        'inline-flex items-center gap-1.5 text-13 font-semibold',
        fg,
        variant === 'pill' ? `${bg} rounded-pill px-3 py-1.5` : '',
        className,
      ].join(' ')}
    >
      <span aria-hidden="true" className="h-1.5 w-1.5 shrink-0 rounded-pill bg-current" />
      {label}
    </span>
  )
}
