export const ENDPOINTS = {
  // The public demo's tables and reset time; 404 on any other deployment.
  demo: '/v1/demo',
  auth: {
    login:        '/v1/auth/customer/login',
    register:     '/v1/auth/customer/register',
    loginGoogle:  '/auth/customer/google',
    refresh:      '/v1/auth/customer/refresh',
    logout:       '/auth/logout',
    me:           '/v1/auth/customer/me',
    // The staff's accounts, not the guests': reached from the password reset email.
    resetPassword: '/v1/auth/reset-password',
  },
  menu: {
    public:     (qrCode: string) => `/v1/menu/public/${qrCode}`,
    categories: '/v1/categories',
    products:   '/v1/menu/products',
  },
  orders: {
    base:   '/v1/orders',
    status: (id: string) => `/orders/${id}/status`,
  },
  payments: {
    config:  '/v1/payments/config',
    bill:    (paymentId: string) => `/v1/payments/bill/${paymentId}`,
    cancel:  (paymentId: string) => `/v1/payments/bill/${paymentId}/cancel`,
    receipt: (paymentId: string) => `/v1/payments/bill/${paymentId}/receipt`,
  },
  tables: {
    // The table's open bill, one order per round; read with the table session token.
    activeOrders: (tableId: string) => `/v1/tables/${tableId}/orders/active`,
    serviceRequests: (tableId: string) => `/v1/tables/${tableId}/service-requests`,
    // The bill several guests pay from their own phones.
    bill:            (tableId: string) => `/v1/tables/${tableId}/bill`,
    billPayments:    (tableId: string) => `/v1/tables/${tableId}/bill/payments`,
    // A bill of nothing, which no card payment can settle.
    billClose:       (tableId: string) => `/v1/tables/${tableId}/bill/close`,
  },
  tracking: {
    order:            (id: string) => `/v1/orders/${id}/tracking`,
    rating:           (id: string) => `/v1/orders/${id}/rating`,
    pushSubscription: (id: string) => `/v1/orders/${id}/push-subscription`,
  },
  webPush: {
    publicKey: '/v1/web-push/public-key',
  },
  loyalty: {
    profile: '/v1/loyalty/profile',
    history: '/loyalty/history',
  },
  serviceRequests: {
    create: '/v1/service-requests',
  },
  promotions: {
    active: (restaurantId: string) => `/v1/restaurants/${restaurantId}/promotions`,
  },
  recommendations: {
    list: '/v1/recommendations',
  },
  experiments: {
    assignment: (key: string) => `/v1/experiments/${key}/assignment`,
    events:     '/v1/experiments/events',
  },
  profile: {
    me:                  '/profile/me',
    avatar:              '/profile/me/avatar',
    history:             '/v1/profile/orders',
    historyById:         (id: string) => `/profile/orders/${id}`,
    paymentMethods:      '/profile/payment-methods',
    deletePaymentMethod: (id: string) => `/profile/payment-methods/${id}`,
    favorites:           '/profile/favorites',
    toggleFavorite:      (restaurantId: string) => `/profile/favorites/${restaurantId}`,
  },
  hubs: {
    orders:        '/hubs/orders',
    orderTracking: '/hubs/order-tracking',
    // Guests with a table session token: menu availability and table updates.
    tableSession:  '/ws/order-tracking',
  },
} as const
