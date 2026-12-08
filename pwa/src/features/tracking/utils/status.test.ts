import { describe, expect, it } from 'vitest'
import {
  applyStatusChange, currentStep, minutesLeft, shortOrderNumber, stepTimes, type Tracking,
} from './status'

const tracking: Tracking = {
  id:               'o1',
  orderNumber:      '#2026-0851',
  tableId:          't1',
  tableName:        'Mesa 4',
  status:           'Preparing',
  createdAt:        '2026-12-08T19:41:00Z',
  estimatedReadyAt: '2026-12-08T19:55:00Z',
  history: [
    { status: 'Pending',   changedAt: '2026-12-08T19:41:00Z' },
    { status: 'Confirmed', changedAt: '2026-12-08T19:41:30Z' },
    { status: 'Preparing', changedAt: '2026-12-08T19:42:00Z' },
  ],
}

describe('currentStep', () => {
  it.each([
    ['Pending',   'received'],
    ['Confirmed', 'received'],
    ['Preparing', 'kitchen'],
    ['Ready',     'ready'],
    ['Served',    'served'],
  ] as const)('maps %s to %s', (status, step) => {
    expect(currentStep(status, [])).toBe(step)
  })

  it('has no step for a cancelled order', () => {
    expect(currentStep('Cancelled', tracking.history)).toBeNull()
  })

  it('keeps a paid order on the last kitchen step it reached', () => {
    expect(currentStep('Paid', tracking.history)).toBe('kitchen')
    expect(currentStep('Paid', [...tracking.history, { status: 'Served', changedAt: '2026-12-08T20:00:00Z' }]))
      .toBe('served')
  })
})

describe('stepTimes', () => {
  it('takes the order time for received and the first change for the others', () => {
    expect(stepTimes(tracking)).toEqual({
      received: '2026-12-08T19:41:00Z',
      kitchen:  '2026-12-08T19:42:00Z',
    })
  })
})

describe('minutesLeft', () => {
  const now = new Date('2026-12-08T19:43:00Z').getTime()

  it('rounds up to whole minutes', () => {
    expect(minutesLeft('2026-12-08T19:54:30Z', now)).toBe(12)
  })

  it('is null without an estimate or once it has passed', () => {
    expect(minutesLeft(null, now)).toBeNull()
    expect(minutesLeft('2026-12-08T19:42:00Z', now)).toBeNull()
  })
})

describe('shortOrderNumber', () => {
  it('keeps the daily sequence', () => {
    expect(shortOrderNumber('#2026-0851')).toBe('0851')
    expect(shortOrderNumber('#77')).toBe('77')
  })
})

describe('applyStatusChange', () => {
  it('moves the status on and records when', () => {
    const next = applyStatusChange(tracking, {
      status: 'Ready', changedAt: '2026-12-08T19:53:00Z', estimatedReadyAt: null,
    })
    expect(next.status).toBe('Ready')
    expect(next.estimatedReadyAt).toBeNull()
    expect(stepTimes(next).ready).toBe('2026-12-08T19:53:00Z')
  })

  it('does not move a step time when a status repeats', () => {
    const next = applyStatusChange(tracking, {
      status: 'Preparing', changedAt: '2026-12-08T19:50:00Z', estimatedReadyAt: tracking.estimatedReadyAt,
    })
    expect(stepTimes(next).kitchen).toBe('2026-12-08T19:42:00Z')
  })
})
