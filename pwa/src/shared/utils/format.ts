import i18next from 'i18next'

// Numbers and dates follow the language the customer picked in the app, so the
// copy and the figures never disagree. Before i18next starts, the browser decides.
function currentLocale(): string {
  return i18next.resolvedLanguage ?? navigator.language
}

export function formatCurrency(amount: number): string {
  return new Intl.NumberFormat(currentLocale(), {
    style:    'currency',
    currency: 'EUR',
  }).format(amount)
}

export function formatNumber(value: number): string {
  return new Intl.NumberFormat(currentLocale()).format(value)
}

/** Formats a fraction (0.10) as a locale percentage: "10 %" in es, "10%" in en. */
export function formatPercent(fraction: number): string {
  return new Intl.NumberFormat(currentLocale(), {
    style:                 'percent',
    maximumFractionDigits: 2,
  }).format(fraction)
}

export function formatDate(
  date: string | Date,
  options: Intl.DateTimeFormatOptions = { day: 'numeric', month: 'short', year: 'numeric' },
): string {
  return new Intl.DateTimeFormat(currentLocale(), options).format(
    typeof date === 'string' ? new Date(date) : date,
  )
}
