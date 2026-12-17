import { useEffect, useState } from 'react'

/**
 * Turns true once `ready` has been rendered and painted and the browser has a moment to spare,
 * and stays true. Work the first screen can do without (the bottom sheets' code, live updates)
 * starts then instead of competing with it. The load event is too early for this: the page
 * finishes loading before the menu has even arrived.
 */
export function useAfterPaint(ready: boolean): boolean {
  const [done, setDone] = useState(false)

  useEffect(() => {
    if (!ready || done) return

    let timer: ReturnType<typeof setTimeout> | undefined
    let idle: number | undefined
    // The frame callback runs before the paint and the timeout after it.
    const frame = requestAnimationFrame(() => {
      timer = setTimeout(() => {
        if ('requestIdleCallback' in window) idle = window.requestIdleCallback(() => setDone(true), { timeout: 2000 })
        else setDone(true)
      }, 0)
    })

    return () => {
      cancelAnimationFrame(frame)
      clearTimeout(timer)
      if (idle !== undefined) window.cancelIdleCallback(idle)
    }
  }, [ready, done])

  return done
}
