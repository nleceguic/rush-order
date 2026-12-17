import { Suspense, lazy, useDeferredValue, useEffect, useMemo, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useLocation, useNavigate, useSearchParams } from 'react-router-dom'
import { useTableContext } from './TableLayout'
import { useMenu } from './hooks/useMenu'
import { useMenuAvailability } from './hooks/useMenuAvailability'
import { useAfterPaint } from './hooks/useAfterPaint'
import { useMenuFilters } from './hooks/useMenuFilters'
import { useMenuSearch } from './hooks/useMenuSearch'
import { usePromotions } from './hooks/usePromotions'
import { useCategoryScroll } from './hooks/useCategoryScroll'
import { allergensOnMenu } from './utils/allergens'
import { RestaurantSkeleton } from './components/RestaurantSkeleton'
import { MenuHeader } from './components/MenuHeader'
import { CategoryNav } from './components/CategoryNav'
import { FilterBar } from './components/FilterBar'
import { CategorySection } from './components/CategorySection'
import { SearchResults } from './components/SearchResults'
import { PromoCarousel } from './components/PromoCard'
import { CartBar } from './components/CartBar'
import { AccountButton } from './components/AccountButton'
import { AuthSheet } from '@features/auth/AuthSheet'
import { PastOrdersPanel } from '@features/cart/components/PastOrdersPanel'
import { Button } from '@shared/components/Button'
import type { CartRouteState } from '@features/cart/CartPage'
import { useCartStore } from '@shared/store/cartStore'
import type { MenuCategory, MenuProduct } from './types'

const NO_CATEGORIES: MenuCategory[] = []

// The two bottom sheets bring the drawer and its dialog primitives, which the menu does not need
// to paint. They load once the menu is on screen, or as soon as the guest opens one.
const AllergenSheet = lazy(() =>
  import('./components/AllergenSheet').then((m) => ({ default: m.AllergenSheet })))
const ProductDetailSheet = lazy(() =>
  import('./components/ProductDetailSheet').then((m) => ({ default: m.ProductDetailSheet })))

// The open dish lives in the address (?dish=<id>), so the phone's back button closes it
// and a shared link opens it.
const DISH_PARAM = 'dish'

interface DishSheetState { dishSheet?: boolean }

export default function QrMenuPage() {
  const { t, i18n } = useTranslation()
  const { qrToken, qr } = useTableContext()
  const locale = i18n.resolvedLanguage ?? 'es'

  const [searchParams, setSearchParams]   = useSearchParams()
  const location                          = useLocation()
  const navigate                          = useNavigate()
  const selectedId                        = searchParams.get(DISH_PARAM)
  const [allergensOpen, setAllergensOpen] = useState(false)
  const [searchOpen, setSearchOpen]       = useState(false)
  const [authOpen, setAuthOpen]           = useState(false)
  const headerRef = useRef<HTMLElement>(null)

  const completedOrders = useCartStore((s) => s.completedOrders)
  const hasCart         = useCartStore((s) => s.items.length > 0)

  // The menu hangs off the code in the address, so it loads alongside the table, not after it.
  const menu = useMenu(qrToken, locale)
  const { data: promotions } = usePromotions(qr?.restaurantId)

  const allCategories = menu.data?.categories ?? NO_CATEGORIES
  const {
    diets, excludedAllergens, toggleDiet, setExcludedAllergens, clearFilters, filteredCategories, isFiltering,
  } = useMenuFilters(allCategories)
  const { query, setQuery, results, isSearching } = useMenuSearch(filteredCategories)

  const visibleCategories = useMemo(
    () => filteredCategories.filter((c) => c.products.length > 0),
    [filteredCategories],
  )
  // Building every dish in one go held a mid-range phone's main thread for over a second. The
  // deferred copy lets React build the list in slices it can interrupt, once the header and the
  // chips are on screen; a filter change stays responsive the same way.
  const shownCategories = useDeferredValue(visibleCategories)
  const menuOnScreen = useAfterPaint(menu.data !== undefined && shownCategories === visibleCategories)
  useMenuAvailability(qrToken, menuOnScreen)
  const visibleIds = useMemo(() => visibleCategories.map((c) => c.id), [visibleCategories])
  const { activeId, navRef, scrollToCategory } = useCategoryScroll(visibleIds, headerRef)

  const allergenOptions = useMemo(() => allergensOnMenu(allCategories), [allCategories])
  const dishCount = visibleCategories.reduce((n, c) => n + c.products.length, 0)

  // Looked up on every render so the open sheet follows live availability changes.
  const selected: MenuProduct | null = selectedId === null
    ? null
    : allCategories.flatMap((c) => c.products).find((p) => p.id === selectedId) ?? null

  const withDish = (id: string | null) => (current: URLSearchParams) => {
    const next = new URLSearchParams(current)
    if (id === null) next.delete(DISH_PARAM)
    else next.set(DISH_PARAM, id)
    return next
  }
  const openProduct = (product: MenuProduct) =>
    setSearchParams(withDish(product.id), { state: { dishSheet: true } satisfies DishSheetState })
  // Opening pushed an entry, so going back removes it just as the back button would. A dish
  // reached through a link has no entry of ours behind it: drop the parameter in place instead.
  const closeProduct = () => {
    if ((location.state as DishSheetState | null)?.dishSheet === true) void navigate(-1)
    else setSearchParams(withDish(null), { replace: true })
  }

  // A link to a dish that is no longer on the menu should not leave a dead parameter behind.
  const unknownDish = menu.data !== undefined && selectedId !== null && selected === null
  useEffect(() => {
    if (unknownDish) setSearchParams(withDish(null), { replace: true })
  }, [unknownDish, setSearchParams])
  const closeSearch = () => {
    setSearchOpen(false)
    setQuery('')
  }

  if (qr === undefined || (menu.isPending && menu.fetchStatus !== 'idle')) return <RestaurantSkeleton />

  if (menu.data === undefined) {
    return (
      <div className="mx-auto flex min-h-dvh max-w-md flex-col items-center justify-center gap-4 bg-light-bg px-6 text-center text-light-text">
        <h1 className="text-20 font-bold">{t('menu.loadError')}</h1>
        <p className="text-15 text-light-text-muted">{t('menu.loadErrorHint')}</p>
        <Button size={56} loading={menu.isFetching} onClick={() => { void menu.refetch() }}>
          {t('action.retry')}
        </Button>
      </div>
    )
  }

  return (
    <div className="mx-auto min-h-dvh max-w-md bg-light-bg text-light-text">
      <MenuHeader
        ref={headerRef}
        restaurantName={qr.restaurantName}
        tableName={qr.name}
        backTo={`/menu/${qrToken}`}
        searching={searchOpen}
        query={query}
        onQueryChange={setQuery}
        onOpenSearch={() => setSearchOpen(true)}
        onCloseSearch={closeSearch}
        account={<AccountButton onSignIn={() => setAuthOpen(true)} />}
      >
        {visibleCategories.length > 0 && (
          <CategoryNav
            categories={visibleCategories}
            activeId={activeId}
            navRef={navRef}
            onSelect={scrollToCategory}
          />
        )}
      </MenuHeader>

      <main
        id="main-content"
        className={`flex flex-col gap-3 px-4 pt-4 ${hasCart ? 'pb-[104px]' : 'pb-6'}`}
      >
        <FilterBar
          diets={diets}
          onToggleDiet={toggleDiet}
          excludedCount={excludedAllergens.length}
          onOpenAllergens={() => setAllergensOpen(true)}
        />

        {isSearching ? (
          <SearchResults groups={results} query={query.trim()} onOpenProduct={openProduct} />
        ) : (
          <>
            <PromoCarousel promotions={promotions ?? []} />

            {visibleCategories.length === 0 && isFiltering ? (
              <div role="status" className="flex flex-col items-center gap-2 py-16 text-center">
                <p className="text-16 font-semibold">{t('menu.noResults')}</p>
                <p className="text-14 text-light-text-muted">{t('menu.noResultsHint')}</p>
                <Button variant="secondary" onClick={clearFilters} className="mt-2">
                  {t('menu.clearFilters')}
                </Button>
              </div>
            ) : visibleCategories.length === 0 ? (
              <div role="status" className="flex flex-col items-center gap-2 px-6 py-16 text-center">
                <p className="text-16 font-semibold">{t('menu.empty')}</p>
                <p className="text-14 text-light-text-muted">{t('menu.emptyHint')}</p>
              </div>
            ) : (
              shownCategories.map((category) => (
                <CategorySection key={category.id} category={category} onOpenProduct={openProduct} />
              ))
            )}

            {completedOrders.length > 0 && <PastOrdersPanel orders={completedOrders} />}
          </>
        )}
      </main>

      {(menuOnScreen || allergensOpen || selected !== null) && (
        <Suspense fallback={null}>
          <AllergenSheet
            open={allergensOpen}
            onOpenChange={setAllergensOpen}
            options={allergenOptions}
            excluded={excludedAllergens}
            onChange={setExcludedAllergens}
            dishCount={dishCount}
          />
          <ProductDetailSheet product={selected} onClose={closeProduct} />
        </Suspense>
      )}

      <CartBar
        hidden={selected !== null}
        onClick={() => { void navigate(`/menu/${qrToken}/cart`, { state: { fromMenu: true } satisfies CartRouteState }) }}
      />

      <AuthSheet open={authOpen} onClose={() => setAuthOpen(false)} />
    </div>
  )
}
