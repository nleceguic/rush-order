import { useQuery } from '@tanstack/react-query'
import { loadStripe, type Stripe } from '@stripe/stripe-js'
import { fetchPublishableKey } from '../api'

// loadStripe injects Stripe.js once; keep the promise so every mount shares it.
const loaded = new Map<string, Promise<Stripe | null>>()

function stripeFor(key: string): Promise<Stripe | null> {
  let promise = loaded.get(key)
  if (promise === undefined) {
    promise = loadStripe(key)
    loaded.set(key, promise)
  }
  return promise
}

/** Stripe.js, loaded with the publishable key the API hands out. */
export function useStripeLoader() {
  return useQuery<Stripe>({
    queryKey: ['stripe'],
    queryFn:  async () => {
      const key = await fetchPublishableKey()
      if (key.length === 0) throw new Error('Card payments are not configured.')
      const stripe = await stripeFor(key)
      if (stripe === null) throw new Error('Stripe.js did not load.')
      return stripe
    },
    staleTime: Infinity,
    retry: 1,
  })
}
