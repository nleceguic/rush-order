export type KitchenStatus =
  | { open: true;  closesAt: string | null }
  | { open: false; opensAt: string }

function toMinutes(hhmm: string): number {
  const [h = '0', m = '0'] = hhmm.split(':')
  return Number(h) * 60 + Number(m)
}

// Minutes since midnight on the restaurant's wall clock, whatever zone the phone is in.
function minutesInZone(now: Date, timeZone: string): number {
  let parts: Intl.DateTimeFormatPart[]
  try {
    parts = new Intl.DateTimeFormat('en-GB', {
      timeZone, hour: '2-digit', minute: '2-digit', hourCycle: 'h23',
    }).formatToParts(now)
  } catch {
    // An unknown zone name throws; the phone's own clock is the best remaining guess.
    return now.getHours() * 60 + now.getMinutes()
  }
  const hour   = Number(parts.find((p) => p.type === 'hour')?.value ?? 0)
  const minute = Number(parts.find((p) => p.type === 'minute')?.value ?? 0)
  return hour * 60 + minute
}

/**
 * Whether the kitchen takes orders right now. Hours are the restaurant's local HH:mm; a closing
 * time earlier than the opening time means the kitchen closes after midnight, and equal times
 * mean it never closes.
 */
export function kitchenStatus(
  opensAt: string, closesAt: string, timeZone: string, now: Date = new Date(),
): KitchenStatus {
  const open  = toMinutes(opensAt)
  const close = toMinutes(closesAt)
  if (open === close) return { open: true, closesAt: null }

  const current = minutesInZone(now, timeZone)
  const isOpen  = open < close
    ? current >= open && current < close
    : current >= open || current < close

  return isOpen ? { open: true, closesAt } : { open: false, opensAt }
}
