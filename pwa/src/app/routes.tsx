/* eslint-disable react-refresh/only-export-components -- route module, not hot-reloaded as a component */
import { Navigate, createBrowserRouter } from 'react-router-dom'
import { lazy, Suspense, type ReactNode } from 'react'
import { Spinner } from '@shared/components/Spinner'

// Every guest starts on the welcome screen or the menu of a table: they come in the first bundle,
// so opening a QR code waits for one round of scripts instead of three.
import TableLayout from '@features/menu/TableLayout'
import LandingPage from '@features/menu/LandingPage'
import QrMenuPage from '@features/menu/QrMenuPage'

const CartPage      = lazy(() => import('@features/cart/CartPage'))

const DEV_TABLE_QR = import.meta.env.VITE_RESTAURANT_ID ?? 'demo'
const BillPage          = lazy(() => import('@features/payment/BillPage'))
const TrackingPage      = lazy(() => import('@features/tracking/TrackingPage'))
const TrackingRedirect  = lazy(() => import('@features/tracking/TrackingRedirect'))
const LoyaltyPage       = lazy(() => import('@features/loyalty/LoyaltyPage'))
const ProfilePage       = lazy(() => import('@features/profile/ProfilePage'))
const OrderHistoryPage  = lazy(() => import('@features/profile/OrderHistoryPage'))
const DemoPage          = lazy(() => import('@features/demo/DemoPage'))
const StaffPage         = lazy(() => import('@features/staff/StaffPage'))
const ResetPasswordPage = lazy(() => import('@features/staff/ResetPasswordPage'))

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
      { path: 'bill', element: wrap(<BillPage />) },
    ],
  },

  // Development shortcut: the root opens the table named in VITE_RESTAURANT_ID, a QR code.
  { path: '/',                element: <Navigate to={`/menu/${DEV_TABLE_QR}/order`} replace /> },
  // Older links: tracking lives under the table that ordered.
  { path: '/tracking/:orderId', element: wrap(<TrackingRedirect />) },
  { path: '/loyalty',         element: wrap(<LoyaltyPage />) },
  { path: '/profile',         element: wrap(<ProfilePage />) },
  { path: '/profile/orders',  element: wrap(<OrderHistoryPage />) },
  // How to try the public demo from a phone: its tables' QR codes.
  { path: '/demo',            element: wrap(<DemoPage />) },
  // Where the API's emails lead the restaurant's staff.
  { path: '/staff',           element: wrap(<StaffPage />) },
  { path: '/reset-password',  element: wrap(<ResetPasswordPage />) },
])
