import { useState, type FormEvent } from 'react'
import { useAuth } from '@shared/hooks/useAuth'
import { useScrollLock } from '@shared/hooks/useScrollLock'

interface AuthSheetProps {
  open:    boolean
  onClose: () => void
}

type Tab = 'login' | 'register'

export function AuthSheet({ open, onClose }: AuthSheetProps) {
  const { login, register, loginWithGoogle, continueAsGuest } = useAuth()

  const [tab,      setTab]      = useState<Tab>('login')
  const [name,     setName]     = useState('')
  const [email,    setEmail]    = useState('')
  const [password, setPassword] = useState('')
  const [loading,  setLoading]  = useState(false)
  const [error,    setError]    = useState<string | null>(null)
  useScrollLock(open)

  if (!open) return null

  const reset = () => {
    setName('')
    setEmail('')
    setPassword('')
    setError(null)
    setLoading(false)
  }

  const handleClose = () => {
    reset()
    onClose()
  }

  const handleTabChange = (t: Tab) => {
    setTab(t)
    setError(null)
  }

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault()
    if (loading) return
    setLoading(true)
    setError(null)
    try {
      if (tab === 'login') {
        await login(email, password)
      } else {
        await register(name, email, password)
      }
      handleClose()
    } catch {
      setError(
        tab === 'login'
          ? 'Email o contraseña incorrectos.'
          : 'No se pudo crear la cuenta. Inténtalo de nuevo.',
      )
    } finally {
      setLoading(false)
    }
  }

  const handleGuest = () => {
    continueAsGuest()
    handleClose()
  }

  const inputCls = 'w-full rounded-xl border border-light-border px-4 py-3 text-sm focus:outline-hidden focus:ring-2 focus:ring-ember placeholder:text-light-text-faint'

  return (
    <>
      <div className="fixed inset-0 z-50 bg-light-inverse/40" onClick={handleClose} aria-hidden />
      <div
        role="dialog"
        aria-modal
        aria-label="Iniciar sesión o registrarse"
        className="fixed inset-x-0 bottom-0 z-50 rounded-t-3xl bg-light-surface shadow-2xl px-5 pt-4 pb-10"
        style={{ animation: 'scale-in 0.25s ease' }}
      >
        {/* Handle */}
        <div className="flex justify-center mb-4">
          <div className="h-1 w-10 rounded-full bg-light-border" aria-hidden />
        </div>

        {/* Logo / title */}
        <h2 className="text-xl font-black text-light-text text-center mb-5">
          {tab === 'login' ? 'Bienvenido de nuevo' : 'Crear cuenta'}
        </h2>

        {/* Tab switcher */}
        <div className="flex rounded-xl bg-light-divider p-1 mb-5">
          {(['login', 'register'] as Tab[]).map((t) => (
            <button
              key={t}
              type="button"
              onClick={() => handleTabChange(t)}
              className={[
                'flex-1 rounded-lg py-2 text-sm font-semibold transition-all',
                tab === t ? 'bg-light-surface shadow-sm text-light-text' : 'text-light-text-muted',
              ].join(' ')}
            >
              {t === 'login' ? 'Entrar' : 'Registrarse'}
            </button>
          ))}
        </div>

        <form onSubmit={handleSubmit} className="space-y-3">
          {tab === 'register' && (
            <input
              type="text"
              value={name}
              onChange={(e) => setName(e.target.value)}
              placeholder="Tu nombre"
              required
              autoComplete="name"
              className={inputCls}
            />
          )}
          <input
            type="email"
            value={email}
            onChange={(e) => setEmail(e.target.value)}
            placeholder="Email"
            required
            autoComplete="email"
            className={inputCls}
          />
          <input
            type="password"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            placeholder="Contraseña"
            required
            minLength={8}
            autoComplete={tab === 'login' ? 'current-password' : 'new-password'}
            className={inputCls}
          />

          {error !== null && (
            <p className="text-sm text-light-danger font-medium">{error}</p>
          )}

          <button
            type="submit"
            disabled={loading}
            className="w-full rounded-2xl bg-ember py-3.5 font-bold text-on-ember hover:brightness-95 disabled:opacity-50 transition-colors flex items-center justify-center gap-2"
          >
            {loading ? (
              <div className="h-4 w-4 border-2 border-light-surface border-t-transparent rounded-full animate-spin" />
            ) : tab === 'login' ? 'Entrar' : 'Crear cuenta'}
          </button>
        </form>

        {/* Divider */}
        <div className="relative flex items-center my-4">
          <div className="flex-1 border-t border-light-border" />
          <span className="px-3 text-xs text-light-text-faint">o</span>
          <div className="flex-1 border-t border-light-border" />
        </div>

        {/* Google OAuth */}
        <button
          type="button"
          onClick={loginWithGoogle}
          className="w-full flex items-center justify-center gap-3 rounded-2xl border border-light-border py-3.5 text-sm font-semibold text-light-text hover:border-light-border-strong hover:bg-light-bg transition-colors mb-3"
        >
          {/* Google G icon */}
          <svg className="h-5 w-5" viewBox="0 0 24 24">
            <path fill="#4285F4" d="M22.56 12.25c0-.78-.07-1.53-.2-2.25H12v4.26h5.92c-.26 1.37-1.04 2.53-2.21 3.31v2.77h3.57c2.08-1.92 3.28-4.74 3.28-8.09z"/>
            <path fill="#34A853" d="M12 23c2.97 0 5.46-.98 7.28-2.66l-3.57-2.77c-.98.66-2.23 1.06-3.71 1.06-2.86 0-5.29-1.93-6.16-4.53H2.18v2.84C3.99 20.53 7.7 23 12 23z"/>
            <path fill="#FBBC05" d="M5.84 14.09c-.22-.66-.35-1.36-.35-2.09s.13-1.43.35-2.09V7.07H2.18C1.43 8.55 1 10.22 1 12s.43 3.45 1.18 4.93l2.85-2.22.81-.62z"/>
            <path fill="#EA4335" d="M12 5.38c1.62 0 3.06.56 4.21 1.64l3.15-3.15C17.45 2.09 14.97 1 12 1 7.7 1 3.99 3.47 2.18 7.07l3.66 2.84c.87-2.6 3.3-4.53 6.16-4.53z"/>
          </svg>
          Continuar con Google
        </button>

        {/* Guest */}
        <button
          type="button"
          onClick={handleGuest}
          className="w-full text-center text-sm text-light-text-faint py-1 hover:text-light-text-muted transition-colors"
        >
          Continuar como invitado →
        </button>
      </div>
    </>
  )
}
