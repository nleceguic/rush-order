import { describe, expect, it } from 'vitest'
import type { BillLine, TableBill } from '../api'
import { addEuros, parseTip, shareFor, stillPickable, tipFor, toStripeAmount } from './split'

function line(id: string, lineTotal: number, state: BillLine['state'] = 'Unpaid'): BillLine {
  return { orderItemId: id, orderId: 'o1', name: id, quantity: 1, modifiers: [], lineTotal, state }
}

function bill(overrides: Partial<TableBill> = {}): TableBill {
  return {
    tableId: 't1', tableName: 'Mesa 4', rounds: 2, currency: 'EUR',
    total: 34.5, paid: 0, reserved: 0, remaining: 34.5, isSettled: false,
    splitMode: null, splitParts: null, equalSharesTaken: 0,
    lines: [line('croquetas', 8.5), line('gazpacho', 5.5), line('pan', 7), line('bravas', 5.5), line('cana', 5), line('tarta', 3)],
    ...overrides,
  }
}

const none = new Set<string>()

describe('shareFor', () => {
  it('pays everything left for the whole bill', () => {
    expect(shareFor(bill({ paid: 10, remaining: 24.5 }), 'Full', 2, none)).toEqual({ amount: 24.5, blocked: null })
  })

  it('waits while someone else is paying before taking the whole bill', () => {
    expect(shareFor(bill({ reserved: 5, remaining: 29.5 }), 'Full', 2, none).blocked).toBe('busy')
  })

  it('rounds an equal share up to the cent', () => {
    expect(shareFor(bill(), 'Equal', 4, none).amount).toBe(8.63)
  })

  it('leaves the last share what is left', () => {
    const third = bill({ paid: 25.89, remaining: 8.61, equalSharesTaken: 3, splitMode: 'Equal', splitParts: 4 })
    expect(shareFor(third, 'Equal', 4, none).amount).toBe(8.61)
  })

  it('keeps the number of people the table started with', () => {
    const started = bill({ splitMode: 'Equal', splitParts: 3, equalSharesTaken: 1 })
    expect(shareFor(started, 'Equal', 2, none).blocked).toBe('partsLocked')
    expect(shareFor(started, 'Equal', 3, none).blocked).toBeNull()
  })

  it('refuses another share once every one is taken', () => {
    const full = bill({ splitMode: 'Equal', splitParts: 2, equalSharesTaken: 2, reserved: 17.25, paid: 17.25, remaining: 0 })
    expect(shareFor(full, 'Equal', 2, none).blocked).toBe('sharesTaken')
  })

  it('adds up the dishes ticked', () => {
    expect(shareFor(bill(), 'Items', 2, new Set(['croquetas', 'tarta'])).amount).toBe(11.5)
  })

  it('ignores ticked dishes someone else has paid', () => {
    const paid = bill({ paid: 8.5, remaining: 26, lines: [line('croquetas', 8.5, 'Paid'), line('gazpacho', 5.5), line('tarta', 3)] })
    expect(shareFor(paid, 'Items', 2, new Set(['croquetas', 'tarta'])).amount).toBe(3)
  })

  it('charges the last dishes what is left of a discounted bill', () => {
    const discounted = bill({ total: 33.5, paid: 30.5, remaining: 3, lines: [line('a', 31.5, 'Paid'), line('tarta', 3)] })
    expect(shareFor(discounted, 'Items', 2, new Set(['tarta'])).amount).toBe(3)
    const lastWithDiscount = bill({ total: 33.5, paid: 31.5, remaining: 2, lines: [line('a', 31.5, 'Paid'), line('tarta', 3)] })
    expect(shareFor(lastWithDiscount, 'Items', 2, new Set(['tarta'])).amount).toBe(2)
  })

  it('needs at least one dish', () => {
    expect(shareFor(bill(), 'Items', 2, none).blocked).toBe('nothingPicked')
  })

  it('does not mix an equal split with one by dish', () => {
    expect(shareFor(bill({ splitMode: 'Equal', splitParts: 2 }), 'Items', 2, new Set(['tarta'])).blocked).toBe('modeLocked')
    expect(shareFor(bill({ splitMode: 'Items' }), 'Equal', 2, none).blocked).toBe('modeLocked')
  })

  it('has nothing to pay once the bill is settled', () => {
    expect(shareFor(bill({ rounds: 0, total: 0, remaining: 0, lines: [] }), 'Full', 2, none).blocked).toBe('settled')
  })
})

describe('tipFor', () => {
  it('takes a percentage of the guest part, rounded to the cent', () => {
    expect(tipFor(8.63, { kind: 'percent', percent: 10 })).toBe(0.86)
    expect(tipFor(34.5, { kind: 'percent', percent: 5 })).toBe(1.73)
  })

  it('keeps a typed amount as it is', () => {
    expect(tipFor(10, { kind: 'custom', amount: 2.5 })).toBe(2.5)
    expect(tipFor(10, { kind: 'none' })).toBe(0)
  })
})

describe('parseTip', () => {
  it.each([
    ['2', 2], ['2,5', 2.5], ['2.50', 2.5], [' 3,05 ', 3.05], ['0', 0], ['500', 500],
  ])('reads %s as %s', (input, expected) => {
    expect(parseTip(input)).toBe(expected)
  })

  it.each(['', 'abc', '2,555', '-1', '501', '1.2.3'])('refuses %s', (input) => {
    expect(parseTip(input)).toBeNull()
  })
})

describe('addEuros', () => {
  it('adds without float noise', () => {
    expect(addEuros(0.1, 0.2)).toBe(0.3)
  })
})

describe('stillPickable', () => {
  it('drops dishes others have taken', () => {
    const lines = [line('a', 1, 'Reserved'), line('b', 1), line('c', 1, 'Paid')]
    expect([...stillPickable(lines, new Set(['a', 'b', 'c']))]).toEqual(['b'])
  })
})

describe('toStripeAmount', () => {
  it('hands Stripe whole cents, without float noise', () => {
    expect(toStripeAmount(21)).toBe(2100)
    expect(toStripeAmount(7.35)).toBe(735)
    expect(toStripeAmount(0.1 + 0.2)).toBe(30)
  })
})
