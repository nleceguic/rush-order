import { RouterProvider } from 'react-router-dom'
import { Providers } from './providers'
import { router } from './routes'
import { ToastContainer } from '@shared/components/Toast'
import { SkipLink } from '@shared/components/SkipLink'
import { PwaInstallBanner } from '@shared/components/PwaInstallBanner'
import { DemoBanner } from '@shared/components/DemoBanner'
import { DEMO_MODE } from '@shared/demoMode'

export default function App() {
  return (
    <Providers>
      <SkipLink />
      <DemoBanner demo={DEMO_MODE} />
      <RouterProvider router={router} />
      <ToastContainer />
      <PwaInstallBanner />
    </Providers>
  )
}
