import { Navigate, createBrowserRouter } from 'react-router-dom'
import { lazy, Suspense, type ReactNode } from 'react'
import { Spinner } from '@shared/components/Spinner'

const TableLayout   = lazy(() => import('@features/menu/TableLayout'))
const LandingPage   = lazy(() => import('@features/menu/LandingPage'))
const QrMenuPage    = lazy(() => import('@features/menu/QrMenuPage'))
const CartPage      = lazy(() => import('@features/cart/CartPage'))

const DEV_TABLE_QR = import.meta.env.VITE_RESTAURANT_ID ?? 'demo'
const PaymentPage       = lazy(() => import('@features/payment/PaymentPage'))
const PaymentResultPage = lazy(() => import('@features/payment/PaymentResultPage'))
const TrackingPage      = lazy(() => import('@features/tracking/TrackingPage'))
const TrackingRedirect  = lazy(() => import('@features/tracking/TrackingRedirect'))
const LoyaltyPage       = lazy(() => import('@features/loyalty/LoyaltyPage'))
const ProfilePage       = lazy(() => import('@features/profile/ProfilePage'))
const OrderHistoryPage  = lazy(() => import('@features/profile/OrderHistoryPage'))

// eslint-disable-next-line react-refresh/only-export-components -- route module, not hot-reloaded as a component
function PageFallback() {
  return (
    <div className="flex min-h-screen items-center justify-center">
      <Spinner size="lg" />
    </div>
  )
}

function wrap(element: ReactNode) {
  return <Suspense fallback={<PageFallback />}>{element}</Suspense>
}

export const router = createBrowserRouter([
  // Scanning a table's QR code opens the welcome screen; the menu hangs off the same session.
  {
    path:     '/menu/:qrToken',
    element:  wrap(<TableLayout />),
    children: [
      { index: true,   element: wrap(<LandingPage />) },
      { path: 'order', element: wrap(<QrMenuPage />) },
      { path: 'cart',  element: wrap(<CartPage />) },
      { path: 'orders/:orderId', element: wrap(<TrackingPage />) },
    ],
  },

  // Development shortcut: the root opens the table named in VITE_RESTAURANT_ID, a QR code.
  { path: '/',                element: <Navigate to={`/menu/${DEV_TABLE_QR}/order`} replace /> },
  // static /payment/result MUST come before the dynamic /payment/:orderId
  { path: '/payment/result',   element: wrap(<PaymentResultPage />) },
  { path: '/payment/:orderId', element: wrap(<PaymentPage />) },
  // Older links and the payment screens: tracking lives under the table that ordered.
  { path: '/tracking/:orderId', element: wrap(<TrackingRedirect />) },
  { path: '/loyalty',         element: wrap(<LoyaltyPage />) },
  { path: '/profile',         element: wrap(<ProfilePage />) },
  { path: '/profile/orders',  element: wrap(<OrderHistoryPage />) },
])
