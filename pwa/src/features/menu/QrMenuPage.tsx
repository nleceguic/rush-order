import { useState, useRef, useCallback, useEffect } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useParams } from 'react-router-dom'
import { useQRMenu } from './hooks/useQRMenu'
import { useMenu } from './hooks/useMenu'
import { useMenuFilters } from './hooks/useMenuFilters'
import { useMenuSearch } from './hooks/useMenuSearch'
import { usePromotions } from './hooks/usePromotions'
import { RestaurantHero } from './components/RestaurantHero'
import { RestaurantSkeleton } from './components/RestaurantSkeleton'
import { ProductDetailSheet } from './components/ProductDetailSheet'
import { TableSessionEnded } from './components/TableSessionEnded'
import { SearchBar } from './components/SearchBar'
import { PromoCarousel } from './components/PromoCard'
import { MenuSection } from './MenuSection'
import { CartFlow } from '@features/cart/CartFlow'
import { FloatingCartButton } from '@features/cart/components/FloatingCartButton'
import { PastOrdersPanel } from '@features/cart/components/PastOrdersPanel'
import { useQRSession } from '@features/cart/hooks/useQRSession'
import { AuthSheet } from '@features/auth/AuthSheet'
import { useCartStore } from '@shared/store/cartStore'
import { useAuth } from '@shared/hooks/useAuth'
import { toast } from '@shared/components/Toast'
import type { MenuProduct } from './types'

export default function LandingPage() {
  const { qrToken = '' }         = useParams<{ qrToken: string }>()
  const { t }                    = useTranslation()
  const [locale, setLocale]      = useState('es')
  const [selected, setSelected]  = useState<MenuProduct | null>(null)
  const [cartOpen, setCartOpen]  = useState(false)
  const [authOpen, setAuthOpen]  = useState(false)
  const menuRef                  = useRef<HTMLDivElement>(null)

  const { isAuthenticated, user } = useAuth()
  const completedOrders = useCartStore((s) => s.completedOrders)

  const { data: qrData,   isLoading: qrLoading, error: qrError } = useQRMenu(qrToken)
  const { data: menuData, isLoading: menuLoading } = useMenu(qrData !== undefined ? qrToken : undefined, locale)
  const { data: promotions } = usePromotions(qrData?.restaurantId)

  const isLoading     = qrLoading || (qrData !== undefined && menuLoading)
  const allCategories = menuData?.categories ?? []

  const { activeFilters, toggleFilter, filteredCategories } = useMenuFilters(allCategories)
  const { query, setQuery, results, isSearching }           = useMenuSearch(filteredCategories)

  const availableProductIds = menuData !== undefined
    ? new Set(allCategories.flatMap((c) => c.products.filter((p) => p.isAvailable).map((p) => p.id)))
    : undefined

  // Prefetch menu API and JS chunk as soon as the QR code is known to be valid
  useEffect(() => {
    if (qrData === undefined) return

    const link = document.createElement('link')
    link.rel  = 'prefetch'
    link.href = `/api/v1/menu/public/${qrToken}`
    link.as   = 'fetch'
    link.crossOrigin = 'anonymous'
    document.head.appendChild(link)

    // Eagerly load the MenuPage JS chunk
    void import('@features/menu/MenuPage')

    return () => { document.head.removeChild(link) }
  }, [qrData, qrToken])

  const handleQRWarning = useCallback(() => {
    toast.warning(t('tableSession.warning'))
  }, [t])

  const sessionEndedBy = useQRSession({
    qrCode:           qrToken,
    sessionToken:     qrData?.sessionToken,
    sessionExpiresAt: qrData?.sessionExpiresAt,
    onWarning:        handleQRWarning,
  })

  const handleNewRound = useCallback(() => {
    setCartOpen(false)
  }, [])

  const scrollToMenu = () =>
    menuRef.current?.scrollIntoView({ behavior: 'smooth', block: 'start' })

  if (qrError?.response?.status === 404) return <TableSessionEnded reason="invalidQr" />
  if (sessionEndedBy !== null) return <TableSessionEnded reason={sessionEndedBy} />
  if (isLoading) return <RestaurantSkeleton />

  return (
    <div className="min-h-screen bg-gray-50">
      {/* Sticky header */}
      <header className="sticky top-0 z-30 bg-white border-b shadow-xs px-4 py-2 flex items-center justify-between gap-2 min-h-[52px]">
        {qrData !== undefined && (
          <div className="flex items-center gap-2 min-w-0">
            {qrData.logoUrl !== undefined && (
              <img
                src={qrData.logoUrl}
                alt=""
                className="h-7 w-7 rounded-full object-cover flex-shrink-0"
                loading="eager"
              />
            )}
            <span className="font-semibold text-sm text-light-text truncate">
              {qrData.restaurantName}
            </span>
          </div>
        )}
        <SearchBar value={query} onChange={setQuery} />
        {/* User icon → AuthSheet or profile */}
        {isAuthenticated ? (
          <Link to="/profile" aria-label="Perfil" className="flex-shrink-0">
            <div className="h-8 w-8 rounded-full bg-ember flex items-center justify-center text-on-ember text-sm font-bold">
              {user?.fullName.charAt(0).toUpperCase() ?? '?'}
            </div>
          </Link>
        ) : (
          <button
            type="button"
            onClick={() => setAuthOpen(true)}
            aria-label="Iniciar sesión"
            className="flex-shrink-0 h-8 w-8 rounded-full bg-gray-100 flex items-center justify-center hover:bg-gray-200"
          >
            <svg className="h-4 w-4 text-gray-600" viewBox="0 0 24 24" fill="none" stroke="currentColor">
              <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2} d="M16 7a4 4 0 11-8 0 4 4 0 018 0zM12 14a7 7 0 00-7 7h14a7 7 0 00-7-7z" />
            </svg>
          </button>
        )}
      </header>

      <main>
        {/* Hero */}
        {qrData !== undefined && (
          <RestaurantHero
            data={qrData}
            locale={locale}
            onLocaleChange={setLocale}
            onViewMenu={scrollToMenu}
          />
        )}

        {/* Promotions banner */}
        {(promotions ?? []).length > 0 && (
          <PromoCarousel promotions={promotions ?? []} />
        )}

        {/* Menu section */}
        <div ref={menuRef}>
          <MenuSection
            categories={filteredCategories}
            activeFilters={activeFilters}
            onToggleFilter={toggleFilter}
            searchQuery={query}
            searchResults={results}
            isSearching={isSearching}
            onProductClick={setSelected}
          />
        </div>

        {/* Past orders panel (multi-round) */}
        {completedOrders.length > 0 && (
          <div className="pb-4 pt-2">
            <PastOrdersPanel orders={completedOrders} />
          </div>
        )}
      </main>

      {/* Product detail sheet */}
      <ProductDetailSheet product={selected} onClose={() => setSelected(null)} />

      {/* Floating cart button */}
      <FloatingCartButton
        hidden={selected !== null || cartOpen}
        onClick={() => setCartOpen(true)}
      />

      {/* Full cart + checkout flow */}
      <CartFlow
        open={cartOpen}
        onClose={() => setCartOpen(false)}
        onNewRound={handleNewRound}
        vatRate={qrData?.vatRate}
        onlinePayEnabled={qrData?.onlinePaymentEnabled ?? false}
        availableProductIds={availableProductIds}
        categories={allCategories}
        upsellingEnabled={qrData?.upsellingEnabled ?? true}
      />

      {/* Auth sheet — triggered from header icon */}
      <AuthSheet open={authOpen} onClose={() => setAuthOpen(false)} />
    </div>
  )
}
