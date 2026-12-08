/** Order statuses as the API names them. */
export type OrderStatus = 'Pending' | 'Confirmed' | 'Preparing' | 'Ready' | 'Served' | 'Paid' | 'Cancelled'

/** The four steps the guest sees, in order. */
export const STEPS = ['received', 'kitchen', 'ready', 'served'] as const
export type Step = (typeof STEPS)[number]

export interface StatusChange {
  status:    OrderStatus
  changedAt: string
}

export interface Tracking {
  id:               string
  orderNumber:      string
  tableId:          string
  tableName:        string | null
  status:           OrderStatus
  createdAt:        string
  estimatedReadyAt: string | null
  history:          StatusChange[]
}

const STEP_OF: Partial<Record<OrderStatus, Step>> = {
  Pending:   'received',
  Confirmed: 'received',
  Preparing: 'kitchen',
  Ready:     'ready',
  Served:    'served',
}

/**
 * The step the order is on, or null when it was cancelled. A paid order stays on the last
 * kitchen step it reached: paying up front must not tell the guest the food is on the table.
 */
export function currentStep(status: OrderStatus, history: readonly StatusChange[]): Step | null {
  if (status === 'Cancelled') return null
  const direct = STEP_OF[status]
  if (direct !== undefined) return direct

  let reached = 0
  for (const change of history) {
    const step = STEP_OF[change.status]
    if (step !== undefined) reached = Math.max(reached, STEPS.indexOf(step))
  }
  return STEPS[reached] ?? 'received'
}

/** When each step was first reached; a step not reached yet has no time. */
export function stepTimes(tracking: Pick<Tracking, 'createdAt' | 'history'>): Partial<Record<Step, string>> {
  const times: Partial<Record<Step, string>> = { received: tracking.createdAt }
  const sorted = [...tracking.history].sort((a, b) => a.changedAt.localeCompare(b.changedAt))
  for (const change of sorted) {
    const step = STEP_OF[change.status]
    if (step !== undefined && step !== 'received' && times[step] === undefined) times[step] = change.changedAt
  }
  return times
}

/**
 * Whole minutes left until the kitchen's estimate, rounded up so "in about 1 minute" never
 * shows when the estimate has passed. Null when there is no estimate or it is already behind.
 */
export function minutesLeft(estimatedReadyAt: string | null, now: number): number | null {
  if (estimatedReadyAt === null) return null
  const ms = new Date(estimatedReadyAt).getTime() - now
  if (Number.isNaN(ms) || ms <= 0) return null
  return Math.ceil(ms / 60_000)
}

/** "#2026-0851" → "0851": the guest and the waiter both say the short number. */
export function shortOrderNumber(orderNumber: string): string {
  const match = /-(\d+)$/.exec(orderNumber)
  return match?.[1] ?? orderNumber.replace(/^#/, '')
}

/** Applies a live status change to the cached tracking, keeping the first time of each status. */
export function applyStatusChange(
  tracking: Tracking,
  change: { status: OrderStatus; changedAt: string; estimatedReadyAt: string | null },
): Tracking {
  const seen = tracking.history.some((h) => h.status === change.status)
  return {
    ...tracking,
    status:           change.status,
    estimatedReadyAt: change.estimatedReadyAt,
    history:          seen ? tracking.history : [...tracking.history, { status: change.status, changedAt: change.changedAt }],
  }
}
