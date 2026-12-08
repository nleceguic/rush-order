import { create } from 'zustand'
import { useEffect } from 'react'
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

const TYPE_CLASSES: Record<ToastType, string> = {
  success: 'bg-green-600 text-white',
  error:   'bg-red-600 text-white',
  info:    'bg-light-inverse text-white',
  warning: 'bg-yellow-500 text-white',
}

function ToastEntry({ item, onRemove }: { item: ToastItem; onRemove: () => void }) {
  useEffect(() => {
    const timer = setTimeout(onRemove, item.duration)
    return () => clearTimeout(timer)
  }, [item.duration, onRemove])

  return (
    <div
      className={`flex items-center gap-3 rounded-xl px-4 py-3 shadow-lg text-sm font-medium ${TYPE_CLASSES[item.type]}`}
    >
      <span className="flex-1">{item.message}</span>
      {item.action !== undefined && (
        <button
          type="button"
          onClick={() => {
            item.action?.onClick()
            onRemove()
          }}
          className="-my-2 min-h-touch rounded-md px-2 font-bold text-ember-link underline-offset-2 hover:underline"
        >
          {item.action.label}
        </button>
      )}
      <button onClick={onRemove} className="opacity-70 hover:opacity-100 transition-opacity" aria-label="Cerrar">
        ✕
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
