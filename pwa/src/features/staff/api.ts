import { isAxiosError } from 'axios'
import { apiClient } from '@shared/api/axios'
import { ENDPOINTS } from '@shared/api/endpoints'

/** The release page names every version; these two addresses always serve the latest installer. */
const LATEST_RELEASE = 'https://github.com/nleceguic/rush-order/releases/latest'

export const DESKTOP_DOWNLOADS = {
  windows: `${LATEST_RELEASE}/download/RushOrderDesktop-win-Setup.exe`,
  linux:   `${LATEST_RELEASE}/download/RushOrderDesktop.AppImage`,
  release: LATEST_RELEASE,
} as const

/** The same minimum the API asks for. */
export const MIN_PASSWORD_LENGTH = 8

export type ResetFailure = 'invalidLink' | 'tooManyAttempts' | 'failed'

export async function resetPassword(token: string, newPassword: string): Promise<void> {
  await apiClient.post(ENDPOINTS.auth.resetPassword, { token, newPassword })
}

export function resetFailure(error: unknown): ResetFailure {
  if (!isAxiosError<{ code?: string }>(error)) return 'failed'
  if (error.response?.data.code === 'password_reset.invalid_token') return 'invalidLink'
  return error.response?.status === 429 ? 'tooManyAttempts' : 'failed'
}
