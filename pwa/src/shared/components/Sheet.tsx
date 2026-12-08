import { useRef, useState, type ReactNode } from 'react'
import { Drawer } from 'vaul'

interface CommonProps {
  open:         boolean
  onOpenChange: (open: boolean) => void
  children:     ReactNode
  footer?:      ReactNode
}

interface DefaultSheetProps extends CommonProps {
  variant?:     'default'
  // Every sheet is a dialog and needs an accessible name; hide it visually with titleHidden.
  title:        string
  titleHidden?: boolean
  description?: string
}

// Almost full height, with content from edge to edge (a photo on top, which then carries its
// own close button). The content names the dialog by rendering its heading in a SheetTitle.
interface MediaSheetProps extends CommonProps {
  variant: 'media'
}

type SheetProps = DefaultSheetProps | MediaSheetProps

/** The heading that names a media sheet; render it inside the sheet's content. */
export const SheetTitle = Drawer.Title

/** Bottom sheet the guest can drag down to close; Escape and a tap outside close it too. */
export function Sheet(props: SheetProps) {
  const { open, onOpenChange, children, footer } = props
  const media = props.variant === 'media'
  const description = props.variant === 'media' ? undefined : props.description
  // Sheets open from state, not from a Radix trigger, so Radix has nothing to give focus back
  // to on close. Remember what had it when the sheet opened and return it there.
  const opener = useRef<HTMLElement | null>(null)
  // A screen holds several sheets the guest may never open. The drawer only mounts the first
  // time it opens, and then stays so it can animate closed; until then it costs nothing.
  const [used, setUsed] = useState(open)
  if (open && !used) setUsed(true)
  if (!used) return null

  return (
    // Focus moves into the sheet when it opens and stays there until it closes, so keyboard
    // and screen reader users land on what they opened.
    <Drawer.Root open={open} onOpenChange={onOpenChange} autoFocus>
      <Drawer.Portal>
        <Drawer.Overlay className="fixed inset-0 z-40 bg-light-inverse/40" />
        <Drawer.Content
          // Radix links the description by itself; without one, say so instead of leaving a dangling reference.
          {...(description === undefined ? { 'aria-describedby': undefined } : {})}
          onOpenAutoFocus={() => {
            opener.current = document.activeElement instanceof HTMLElement ? document.activeElement : null
          }}
          onCloseAutoFocus={(event) => {
            if (opener.current?.isConnected !== true) return
            event.preventDefault()
            opener.current.focus()
          }}
          className={[
            'fixed inset-x-0 bottom-0 z-50 mx-auto flex max-w-md flex-col rounded-t-2xl bg-light-surface text-light-text outline-hidden',
            media ? 'h-[94dvh] overflow-hidden' : 'max-h-[92dvh]',
          ].join(' ')}
        >
          {props.variant !== 'media' && (
            <>
              <div aria-hidden="true" className="mx-auto mt-2 h-1.5 w-10 shrink-0 rounded-pill bg-light-border-strong" />
              <div className="flex flex-col gap-1 px-4 pt-3">
                <Drawer.Title className={props.titleHidden === true ? 'sr-only' : 'text-20 font-bold tracking-tight'}>
                  {props.title}
                </Drawer.Title>
                {description !== undefined && (
                  <Drawer.Description className="text-14 text-light-text-muted">
                    {description}
                  </Drawer.Description>
                )}
              </div>
            </>
          )}
          <div
            className={[
              'min-h-0 flex-1 overflow-y-auto overscroll-contain',
              media ? '' : 'px-4 pb-4 pt-3',
            ].join(' ')}
          >
            {children}
          </div>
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
