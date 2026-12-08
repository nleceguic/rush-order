import { create } from 'zustand'
import { useEffect } from 'react'
import { useTranslation } from 'react-i18next'
import { X } from 'lucide-react'
import { generateUUID } from '../utils/deviceFingerprint'

type ToastType = 'success' | 'error' | 'info' | 'warning'

interface ToastAction {
  label:   string
  onClick: () => void
}

interface ToastItem {
  id:       string
  message:  string
  type:     ToastType
  duration: number
  action?:  ToastAction
}

interface ToastStore {
  toasts: ToastItem[]
  push:   (message: string, type?: ToastType, duration?: number, action?: ToastAction) => void
  remove: (id: string) => void
}

const useToastStore = create<ToastStore>()((set) => ({
  toasts: [],
  push:   (message, type = 'info', duration = 3500, action) =>
    set((s) => ({
      toasts: [...s.toasts, { id: generateUUID(), message, type, duration, ...(action !== undefined ? { action } : {}) }],
    })),
  remove: (id) => set((s) => ({ toasts: s.toasts.filter((t) => t.id !== id) })),
}))

// eslint-disable-next-line react-refresh/only-export-components -- imperative toast API lives with its store
export const toast = {
  success: (msg: string, duration?: number) => useToastStore.getState().push(msg, 'success', duration),
  error:   (msg: string, duration?: number) => useToastStore.getState().push(msg, 'error', duration),
  info:    (msg: string, duration?: number) => useToastStore.getState().push(msg, 'info', duration),
  warning: (msg: string, duration?: number) => useToastStore.getState().push(msg, 'warning', duration),
  // Long enough to read the message and reach the button: "Quitado del pedido · Deshacer".
  withAction: (msg: string, action: ToastAction, duration = 6000) =>
    useToastStore.getState().push(msg, 'info', duration, action),
}

// Every toast sits on the dark inverse surface, where its text keeps AA contrast. The kind is
// told by a dot beside the message, which says it in words anyway.
const DOT_CLASSES: Record<ToastType, string> = {
  success: 'bg-state-ok-dot',
  error:   'bg-state-danger-dot',
  info:    'bg-light-inverse-text-muted',
  warning: 'bg-ember',
}

function ToastEntry({ item, onRemove }: { item: ToastItem; onRemove: () => void }) {
  const { t } = useTranslation()
  useEffect(() => {
    const timer = setTimeout(onRemove, item.duration)
    return () => clearTimeout(timer)
  }, [item.duration, onRemove])

  return (
    <div
      data-type={item.type}
      className="flex items-center gap-3 rounded-xl bg-light-inverse py-1 pr-1 pl-4 text-14 font-medium text-light-inverse-text shadow-lg"
    >
      <span aria-hidden="true" className={`h-2 w-2 flex-none rounded-pill ${DOT_CLASSES[item.type]}`} />
      <span className="flex-1 py-2">{item.message}</span>
      {item.action !== undefined && (
        <button
          type="button"
          onClick={() => {
            item.action?.onClick()
            onRemove()
          }}
          className="min-h-touch rounded-md px-2 font-bold text-ember-link underline-offset-2 hover:underline focus-visible:outline-2 focus-visible:outline-ember"
        >
          {item.action.label}
        </button>
      )}
      <button
        type="button"
        onClick={onRemove}
        aria-label={t('action.close')}
        className="flex h-touch w-touch flex-none items-center justify-center rounded-md text-light-inverse-text-muted hover:text-light-inverse-text focus-visible:outline-2 focus-visible:outline-ember"
      >
        <X aria-hidden="true" className="h-4 w-4" />
      </button>
    </div>
  )
}

export function ToastContainer() {
  const { toasts, remove } = useToastStore()

  return (
    // A status region, so screen readers announce each message without moving focus. It sits
    // above the order bar, which stays at the bottom of the menu.
    <div
      role="status"
      aria-live="polite"
      className="fixed bottom-[calc(max(1.25rem,env(safe-area-inset-bottom))+72px)] left-1/2 -translate-x-1/2 z-50 flex flex-col gap-2 w-full max-w-sm px-4 pointer-events-none"
    >
      {toasts.map((t) => (
        <div key={t.id} className="pointer-events-auto">
          <ToastEntry item={t} onRemove={() => remove(t.id)} />
        </div>
      ))}
    </div>
  )
}
