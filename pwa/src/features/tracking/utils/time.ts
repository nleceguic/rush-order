import { formatDate } from '@shared/utils/format'

/** "19:41" in the app's language. */
export function formatTime(iso: string): string {
  return formatDate(iso, { hour: '2-digit', minute: '2-digit' })
}
