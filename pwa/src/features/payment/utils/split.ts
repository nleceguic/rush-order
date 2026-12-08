import type { BillLine, SplitMode, TableBill } from '../api'

export const MIN_PEOPLE = 2
export const MAX_PEOPLE = 12
export const MAX_TIP = 500

/** Tip choices on the bill screen: none, a percentage of the guest's part, or an amount they type. */
export type TipChoice = { kind: 'none' } | { kind: 'percent'; percent: 5 | 10 } | { kind: 'custom'; amount: number }

// Money is added up in cents, as the server does, so the figure shown is the figure charged.
const toCents = (euros: number) => Math.round(euros * 100)
const toEuros = (cents: number) => cents / 100

/** Why the guest cannot pay this way right now, or null when they can. */
export type Blocked = 'busy' | 'modeLocked' | 'partsLocked' | 'sharesTaken' | 'nothingPicked' | 'settled'

export interface Share {
  amount:  number
  blocked: Blocked | null
}

/**
 * The guest's part before the tip, worked out like the server does: the whole remainder, an equal
 * share rounded up to the cent (the last one pays what is left), or the dishes they tick.
 */
export function shareFor(bill: TableBill, mode: SplitMode, people: number, picked: ReadonlySet<string>): Share {
  const remaining = toCents(bill.remaining)
  if (bill.rounds === 0 || bill.isSettled) return { amount: 0, blocked: 'settled' }

  switch (mode) {
    case 'Full':
      return bill.reserved > 0
        ? { amount: toEuros(remaining), blocked: 'busy' }
        : { amount: toEuros(remaining), blocked: null }

    case 'Equal': {
      if (bill.splitMode === 'Items') return { amount: 0, blocked: 'modeLocked' }
      if (bill.splitParts !== null && bill.splitParts !== people) return { amount: 0, blocked: 'partsLocked' }
      if (bill.equalSharesTaken >= people) return { amount: 0, blocked: 'sharesTaken' }
      const share = Math.ceil(toCents(bill.total) / people)
      const amount = bill.equalSharesTaken >= people - 1 ? remaining : Math.min(share, remaining)
      return amount > 0 ? { amount: toEuros(amount), blocked: null } : { amount: 0, blocked: 'busy' }
    }

    case 'Items': {
      if (bill.splitMode === 'Equal') return { amount: 0, blocked: 'modeLocked' }
      const chosen = bill.lines.filter((l) => l.state === 'Unpaid' && picked.has(l.orderItemId))
      if (chosen.length === 0) return { amount: 0, blocked: 'nothingPicked' }
      const unpaid = bill.lines.filter((l) => l.state === 'Unpaid').length
      // Whoever takes the last dishes pays what is left, so a discount on an order is not lost.
      const takesTheRest = unpaid === chosen.length && bill.reserved === 0
      const sum = chosen.reduce((s, l) => s + toCents(l.lineTotal), 0)
      return { amount: toEuros(takesTheRest ? remaining : Math.min(sum, remaining)), blocked: null }
    }
  }
}

/** The tip in euros: a percentage of the guest's part rounded to the cent, or what they typed. */
export function tipFor(share: number, choice: TipChoice): number {
  switch (choice.kind) {
    case 'none':    return 0
    case 'percent': return toEuros(Math.round(toCents(share) * choice.percent / 100))
    case 'custom':  return toEuros(toCents(choice.amount))
  }
}

/** Adds two amounts in euros without float noise (0.1 + 0.2). */
export function addEuros(a: number, b: number): number {
  return toEuros(toCents(a) + toCents(b))
}

export function toStripeAmount(euros: number): number {
  return toCents(euros)
}

/**
 * Reads a tip typed on the numeric keyboard, with a comma or a dot for the cents. Returns null
 * for anything that is not an amount between 0 and the maximum, with at most two decimals.
 */
export function parseTip(input: string): number | null {
  const normalized = input.trim().replace(',', '.')
  if (!/^\d{1,3}(\.\d{0,2})?$/.test(normalized)) return null
  const value = Number(normalized)
  return value <= MAX_TIP ? value : null
}

/** Dishes ticked earlier that someone else has since paid or started paying drop out of the selection. */
export function stillPickable(lines: readonly BillLine[], picked: ReadonlySet<string>): Set<string> {
  return new Set(lines.filter((l) => l.state === 'Unpaid' && picked.has(l.orderItemId)).map((l) => l.orderItemId))
}
