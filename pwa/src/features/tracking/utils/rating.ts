const ASKED_PREFIX = 'rush-order-rating-asked:'

/**
 * Asks for a rating at most once per order in this tab, whichever screen gets there first:
 * tracking when the food is served or the bill once it is paid. Returns whether to ask now.
 */
export function claimRatingPrompt(orderId: string): boolean {
  const key = ASKED_PREFIX + orderId
  if (sessionStorage.getItem(key) !== null) return false
  sessionStorage.setItem(key, '1')
  return true
}
