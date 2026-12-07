import type { ReactNode } from 'react'
import { Drawer } from 'vaul'

interface SheetProps {
  open:          boolean
  onOpenChange:  (open: boolean) => void
  // Every sheet is a dialog and needs an accessible name; hide it visually with titleHidden.
  title:         string
  titleHidden?:  boolean
  description?:  string
  children:      ReactNode
  footer?:       ReactNode
}

/** Bottom sheet the guest can drag down to close; Escape and a tap outside close it too. */
export function Sheet({
  open,
  onOpenChange,
  title,
  titleHidden = false,
  description,
  children,
  footer,
}: SheetProps) {
  return (
    <Drawer.Root open={open} onOpenChange={onOpenChange}>
      <Drawer.Portal>
        <Drawer.Overlay className="fixed inset-0 z-40 bg-light-inverse/40" />
        <Drawer.Content
          // Radix links the description by itself; without one, say so instead of leaving a dangling reference.
          {...(description === undefined ? { 'aria-describedby': undefined } : {})}
          className="fixed inset-x-0 bottom-0 z-50 mx-auto flex max-h-[92dvh] max-w-md flex-col rounded-t-2xl bg-light-surface text-light-text outline-hidden"
        >
          <div aria-hidden="true" className="mx-auto mt-2 h-1.5 w-10 shrink-0 rounded-pill bg-light-border-strong" />
          <div className="flex flex-col gap-1 px-4 pt-3">
            <Drawer.Title className={titleHidden ? 'sr-only' : 'text-20 font-bold tracking-tight'}>
              {title}
            </Drawer.Title>
            {description !== undefined && (
              <Drawer.Description className="text-14 text-light-text-muted">
                {description}
              </Drawer.Description>
            )}
          </div>
          <div className="min-h-0 flex-1 overflow-y-auto overscroll-contain px-4 pb-4 pt-3">{children}</div>
          {footer !== undefined && (
            <div className="border-t border-light-divider px-4 pb-[max(1rem,env(safe-area-inset-bottom))] pt-3">
              {footer}
            </div>
          )}
        </Drawer.Content>
      </Drawer.Portal>
    </Drawer.Root>
  )
}
