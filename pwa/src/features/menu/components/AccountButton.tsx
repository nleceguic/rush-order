import { CircleUserRound } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'
import { IconButton } from '@shared/components/IconButton'
import { focusVisible } from '@shared/components/focus'
import { useAuth } from '@shared/hooks/useAuth'

interface AccountButtonProps {
  onSignIn: () => void
}

// The only way into an account from the table, which loyalty points depend on: signed-in
// guests go to their profile, everyone else straight to the sign-in sheet.
export function AccountButton({ onSignIn }: AccountButtonProps) {
  const { t } = useTranslation()
  const { isAuthenticated, user } = useAuth()

  if (isAuthenticated) {
    return (
      <Link
        to="/profile"
        aria-label={t('nav.profile')}
        className={`inline-flex h-touch w-touch shrink-0 items-center justify-center rounded-pill bg-light-inverse text-15 font-bold text-light-inverse-text ${focusVisible}`}
      >
        <span aria-hidden="true">{user?.fullName.charAt(0).toUpperCase() ?? '?'}</span>
      </Link>
    )
  }

  return (
    <IconButton aria-label={t('menu.signIn')} onClick={onSignIn}>
      <CircleUserRound aria-hidden="true" className="h-5 w-5" />
    </IconButton>
  )
}
