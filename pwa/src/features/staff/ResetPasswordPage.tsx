import { useId, useState, type FormEvent } from 'react'
import { useMutation } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { Link, useSearchParams } from 'react-router-dom'
import { Button } from '@shared/components/Button'
import { focusVisible } from '@shared/components/focus'
import { MIN_PASSWORD_LENGTH, resetFailure, resetPassword } from './api'
import { StaffScreen } from './StaffScreen'

export default function ResetPasswordPage() {
  const { t } = useTranslation()
  const [params] = useSearchParams()
  const token = params.get('token') ?? ''
  const [password, setPassword] = useState('')
  const [repeated, setRepeated] = useState('')
  const [submitted, setSubmitted] = useState(false)
  const reset = useMutation({ mutationFn: (newPassword: string) => resetPassword(token, newPassword) })

  if (reset.isSuccess) {
    return (
      <StaffScreen title={t('resetPassword.doneTitle')} intro={t('resetPassword.doneIntro')}>
        <p role="status" className="text-16">{t('resetPassword.doneBody')}</p>
        <Link
          to="/staff"
          className={`inline-flex min-h-touch items-center text-14 font-semibold underline underline-offset-4 ${focusVisible}`}
        >
          {t('resetPassword.download')}
        </Link>
      </StaffScreen>
    )
  }

  const failure = reset.isError ? resetFailure(reset.error) : null
  if (token === '' || failure === 'invalidLink') {
    return (
      <StaffScreen title={t('resetPassword.title')} intro={t('resetPassword.linkIntro')}>
        <p role="alert" className="rounded-xl bg-light-danger-tint p-4 text-14">{t('resetPassword.invalidLink')}</p>
      </StaffScreen>
    )
  }

  const tooShort = password.length < MIN_PASSWORD_LENGTH
  const different = password !== repeated

  const onSubmit = (e: FormEvent) => {
    e.preventDefault()
    setSubmitted(true)
    if (!tooShort && !different) reset.mutate(password)
  }

  return (
    <StaffScreen title={t('resetPassword.title')} intro={t('resetPassword.intro')}>
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-5">
        <PasswordField
          label={t('resetPassword.password')}
          hint={t('resetPassword.hint', { min: MIN_PASSWORD_LENGTH })}
          error={submitted && tooShort ? t('resetPassword.tooShort', { min: MIN_PASSWORD_LENGTH }) : null}
          value={password}
          onChange={setPassword}
        />
        <PasswordField
          label={t('resetPassword.repeat')}
          error={submitted && !tooShort && different ? t('resetPassword.different') : null}
          value={repeated}
          onChange={setRepeated}
        />
        {failure !== null && (
          <p role="alert" className="rounded-xl bg-light-danger-tint p-4 text-14">{t(`resetPassword.${failure}`)}</p>
        )}
        <Button type="submit" size={56} loading={reset.isPending}>{t('resetPassword.submit')}</Button>
      </form>
    </StaffScreen>
  )
}

interface PasswordFieldProps {
  label:    string
  hint?:    string
  error:    string | null
  value:    string
  onChange: (value: string) => void
}

function PasswordField({ label, hint, error, value, onChange }: PasswordFieldProps) {
  const id = useId()
  const note = error ?? hint
  return (
    <div className="flex flex-col gap-1.5">
      <label htmlFor={id} className="text-14 font-semibold">{label}</label>
      <input
        id={id}
        type="password"
        autoComplete="new-password"
        value={value}
        onChange={(e) => onChange(e.target.value)}
        aria-invalid={error !== null}
        aria-describedby={note !== undefined ? `${id}-note` : undefined}
        className={`h-touch rounded-md border border-light-border-strong bg-light-surface px-3 text-16 text-light-text ${focusVisible}`}
      />
      {note !== undefined && (
        <p
          id={`${id}-note`}
          role={error !== null ? 'alert' : undefined}
          className={`text-13 ${error !== null ? 'text-light-danger' : 'text-light-text-muted'}`}
        >
          {note}
        </p>
      )}
    </div>
  )
}
