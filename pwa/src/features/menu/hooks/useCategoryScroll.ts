import { useState, useEffect, useCallback, useRef, type RefObject } from 'react'

export const sectionId = (categoryId: string) => `cat-section-${categoryId}`
export const chipId    = (categoryId: string) => `cat-chip-${categoryId}`

// Room between the sticky header and the section title after a jump.
const GAP = 8
// A section takes the chip a little before its title reaches the header, once it fills the view.
const LEAD = 64

/**
 * Keeps the category chips and the page in step: the active chip follows the section under the
 * sticky header while the guest scrolls, and tapping a chip scrolls its section to just below it.
 */
export function useCategoryScroll(categoryIds: string[], headerRef: RefObject<HTMLElement | null>) {
  const [activeId, setActiveId] = useState<string | null>(categoryIds[0] ?? null)
  const navRef = useRef<HTMLElement>(null)
  // While a tap scrolls the page, the sections it passes must not take over the chip.
  const jumpingTo = useRef<string | null>(null)
  const idsKey = categoryIds.join('|')

  useEffect(() => {
    const ids = idsKey === '' ? [] : idsKey.split('|')
    if (ids.length === 0) {
      setActiveId(null)
      return
    }

    let frame = 0
    const update = () => {
      frame = 0
      if (jumpingTo.current !== null) return

      const line = (headerRef.current?.getBoundingClientRect().bottom ?? 0) + LEAD
      const atBottom = window.scrollY > 0
        && window.innerHeight + window.scrollY >= document.documentElement.scrollHeight - 2
      let current = ids[0] ?? null
      for (const id of ids) {
        const el = document.getElementById(sectionId(id))
        if (el === null) continue
        if (el.getBoundingClientRect().top <= line) current = id
        else break
      }
      // The last sections may be too short to ever reach the header line.
      if (atBottom) current = ids[ids.length - 1] ?? current
      setActiveId(current)
    }
    const onScroll = () => { if (frame === 0) frame = requestAnimationFrame(update) }

    // Measured on the next frame, with the layout the browser does anyway, rather than forcing
    // one in the middle of the render that put the sections on the page.
    onScroll()
    window.addEventListener('scroll', onScroll, { passive: true })
    window.addEventListener('resize', onScroll)
    return () => {
      if (frame !== 0) cancelAnimationFrame(frame)
      window.removeEventListener('scroll', onScroll)
      window.removeEventListener('resize', onScroll)
    }
  }, [idsKey, headerRef])

  // Bring the active chip into view sideways. scrollIntoView would also cancel a smooth page
  // scroll in progress, so move the chip row by hand.
  useEffect(() => {
    const nav = navRef.current
    if (activeId === null || nav === null) return
    const chip = document.getElementById(chipId(activeId))
    if (chip === null) return
    const left = chip.offsetLeft - (nav.clientWidth - chip.offsetWidth) / 2
    nav.scrollTo?.({ left, behavior: 'smooth' })
  }, [activeId])

  const scrollToCategory = useCallback((id: string) => {
    const el = document.getElementById(sectionId(id))
    if (el === null) return

    setActiveId(id)
    jumpingTo.current = id
    const headerBottom = headerRef.current?.getBoundingClientRect().bottom ?? 0
    const top = el.getBoundingClientRect().top + window.scrollY - headerBottom - GAP
    const reduceMotion = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches === true
    window.scrollTo({ top, behavior: reduceMotion ? 'auto' : 'smooth' })

    // Hand the chip back to the scroll position once the page stops moving.
    let idle = setTimeout(release, 150)
    function release() {
      jumpingTo.current = null
      window.removeEventListener('scroll', onJumpScroll)
    }
    function onJumpScroll() {
      clearTimeout(idle)
      idle = setTimeout(release, 150)
    }
    window.addEventListener('scroll', onJumpScroll, { passive: true })

    // Keyboard and screen reader users land on the section they asked for.
    el.focus({ preventScroll: true })
  }, [headerRef])

  return { activeId, navRef, scrollToCategory }
}
