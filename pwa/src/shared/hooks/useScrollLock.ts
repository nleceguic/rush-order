import { useEffect } from 'react'

// Sheets can stack (the sign-in sheet over the cart), so the page unlocks only when the last
// one closes.
let locks = 0

/** Stops the page behind a sheet or dialog from scrolling while `active` is true. */
export function useScrollLock(active: boolean): void {
  useEffect(() => {
    if (!active) return
    locks += 1
    document.body.style.overflow = 'hidden'
    return () => {
      locks -= 1
      if (locks === 0) document.body.style.overflow = ''
    }
  }, [active])
}
