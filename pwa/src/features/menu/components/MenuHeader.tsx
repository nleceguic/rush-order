import { useEffect, useRef, type ReactNode, type Ref } from 'react'
import { ChevronLeft, Search } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'
import { IconButton } from '@shared/components/IconButton'
import { focusVisible } from '@shared/components/focus'

interface MenuHeaderProps {
  ref?:           Ref<HTMLElement>
  restaurantName: string
  tableName:      string
  backTo:         string
  searching:      boolean
  query:          string
  onQueryChange:  (query: string) => void
  onOpenSearch:   () => void
  onCloseSearch:  () => void
  account:        ReactNode
  /** The category chips, hidden while searching. */
  children?:      ReactNode
}

export function MenuHeader({
  ref, restaurantName, tableName, backTo, searching, query, onQueryChange, onOpenSearch, onCloseSearch, account, children,
}: MenuHeaderProps) {
  const { t } = useTranslation()
  const inputRef  = useRef<HTMLInputElement>(null)
  const searchRef = useRef<HTMLButtonElement>(null)
  const wasSearching = useRef(searching)

  // Move focus into the field when search opens and back to its button when it closes.
  useEffect(() => {
    if (searching) inputRef.current?.focus()
    else if (wasSearching.current) searchRef.current?.focus()
    wasSearching.current = searching
  }, [searching])

  return (
    <header
      ref={ref}
      className="sticky top-0 z-20 flex flex-col gap-3.5 border-b border-light-border bg-light-bg px-4 pt-4 pb-3"
    >
      {searching ? (
        <div className="flex items-center gap-2" role="search">
          <div className="relative flex-1">
            <Search aria-hidden="true" className="pointer-events-none absolute top-1/2 left-4 h-5 w-5 -translate-y-1/2 text-light-text-muted" />
            <input
              ref={inputRef}
              type="search"
              value={query}
              onChange={(e) => onQueryChange(e.target.value)}
              onKeyDown={(e) => { if (e.key === 'Escape') onCloseSearch() }}
              placeholder={t('menu.searchPlaceholder')}
              aria-label={t('menu.search')}
              enterKeyHint="search"
              className={`h-touch w-full rounded-pill border border-light-border-strong bg-light-surface pr-4 pl-11 text-15 text-light-text placeholder:text-light-text-faint [&::-webkit-search-cancel-button]:appearance-none focus:border-light-inverse focus:ring-0 ${focusVisible}`}
            />
          </div>
          <button
            type="button"
            onClick={onCloseSearch}
            className={`h-touch shrink-0 rounded-md px-2 text-14 font-semibold text-light-text ${focusVisible}`}
          >
            {t('menu.searchCancel')}
          </button>
        </div>
      ) : (
        <div className="flex items-center gap-2.5">
          <Link
            to={backTo}
            aria-label={t('menu.back')}
            className={`inline-flex h-touch w-touch shrink-0 items-center justify-center rounded-pill border border-light-border bg-light-surface text-light-text hover:bg-light-bg ${focusVisible}`}
          >
            <ChevronLeft aria-hidden="true" className="h-5 w-5" />
          </Link>
          <div className="flex min-w-0 flex-1 flex-col">
            <h1 className="truncate text-16 font-bold">{restaurantName}</h1>
            <span className="truncate text-13 text-light-text-muted">{tableName}</span>
          </div>
          <IconButton ref={searchRef} aria-label={t('menu.search')} onClick={onOpenSearch}>
            <Search aria-hidden="true" className="h-5 w-5" />
          </IconButton>
          {account}
        </div>
      )}
      {!searching && children}
    </header>
  )
}
