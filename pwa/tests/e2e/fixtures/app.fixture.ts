import { test as base, expect } from '@playwright/test'
import { RestaurantApiHelper, type DemoTable } from '../helpers/RestaurantApiHelper'

export { expect }

/** Mesa 1 keeps a fixed QR code in the demo seed; read-only checks use it. */
export const DEMO_QR = process.env.TEST_QR_TOKEN ?? 'DEMOTABLE001'

/**
 * The demo tables each spec sends orders to, one per browser, so parallel tests never share a
 * bill. They start without one. Mesa 1 is left for read-only checks; reserved tables and the one
 * waiting to be cleaned take no orders, so they are skipped.
 */
const TABLES = {
  journey:      ['Mesa 13', 'Mesa 14'],
  offline:      ['Mesa 15', 'Mesa 16'],
  payment:      ['Mesa 17', 'Mesa 18'],
  screens:      ['Mesa 10', 'Barra 1'],
  keyboard:     ['Barra 2', 'Barra 3'],
  screenReader: ['Mesa 8', 'Barra 4'],
  screenshots:  ['Mesa 11', 'Mesa 11'],
} as const

interface AppFixtures {
  api: RestaurantApiHelper
  /**
   * The table a spec sends its orders to, in this browser. It also keeps the demo kitchen open,
   * which otherwise only takes orders at meal times; the read-only checks that run against
   * deployed environments never ask for a table.
   */
  ownTable: (use: keyof typeof TABLES) => Promise<DemoTable>
}

export const test = base.extend<AppFixtures>({
  api: async ({ request }, use) => {
    const api = new RestaurantApiHelper(request)
    if (!(await api.isHealthy())) base.skip(true, 'The API is not reachable')
    await use(api)
  },

  ownTable: async ({ api }, use, testInfo) => {
    const browser = testInfo.project.name === 'webkit' ? 1 : 0
    await use(async (key) => {
      await api.openKitchenAllDay()
      return api.table(TABLES[key][browser])
    })
  },
})
