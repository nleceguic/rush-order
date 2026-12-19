# Avisos de mesa: llamar al camarero y pedir la cuenta

Diseño implementado y vigente. Un comensal con la sesión de mesa del QR puede llamar al camarero o pedir la
cuenta. El personal lo ve al momento en el escritorio, lo reconoce ("voy") y
lo resuelve; el comensal ve cada cambio en su móvil.

## Modelo

`TableServiceRequest` (tabla `table_service_requests`, con RLS como el resto)
guarda mesa, restaurante, tipo (`CallWaiter`, `RequestBill`), estado y fechas,
y quién lo reconoció y quién lo resolvió.

| Estado | Cómo se llega |
|---|---|
| `Pending` | Al crearlo. |
| `Acknowledged` | Alguien del personal lo reconoce. Sólo desde `Pending`. |
| `Resolved` | Lo resuelve el personal (desde `Pending` o `Acknowledged`) o el sistema al cobrar la mesa. |

Un aviso está **abierto** mientras no está resuelto. Cada mesa tiene como mucho
un aviso abierto de cada tipo: si el comensal vuelve a pulsar, o pulsa otro
comensal de la misma mesa, la API devuelve el que ya existe con `200` en lugar
de crear otro con `201`. Un índice único parcial lo garantiza también en la
base de datos.

Cuando un pedido pasa a `Paid` y la mesa ya no tiene otros pedidos sin pagar
ni cancelar, su aviso `RequestBill` abierto se resuelve solo, en la misma
transacción, sin `ResolvedByUserId`. Da igual por dónde llegue el pago: tarjeta
desde la PWA, webhook de Stripe o cobro en caja.

## API

| Endpoint | Quién |
|---|---|
| `POST /api/v1/service-requests` `{ tableId, type }` | Comensal (sólo su mesa) o personal |
| `GET /api/v1/service-requests?restaurantId=` | Personal: avisos abiertos, el más antiguo primero |
| `POST /api/v1/service-requests/{id}/acknowledge` | Personal |
| `POST /api/v1/service-requests/{id}/resolve` | Personal |

"Personal" son los roles `Admin`, `Owner`, `Manager` y `Waiter`.

## Tiempo real

Los dos eventos llevan el mismo `TableServiceRequestDto` (`id`, `restaurantId`,
`tableId`, `tableName`, `type`, `status`, `createdAt`, `acknowledgedAt`,
`resolvedAt`), sin ids de personal porque también llega al móvil del comensal.

- **Personal:** `RestaurantHub` (`/ws/restaurant`), grupo del restaurante tras
  `JoinRestaurantAsync`. Eventos `ServiceRequestCreated` y
  `ServiceRequestUpdated`.
- **Comensal:** `OrderTrackingHub` (`/ws/order-tracking`) conectando con el
  token de sesión como `access_token` y llamando a `JoinTableAsync()`. La mesa
  sale del token, no del cliente. Recibe los mismos dos eventos de su mesa.

Los eventos se envían después del commit. Los eventos de dominio se procesan
antes de guardar, y si el escritorio recibiera el aviso antes de que existiera
en la base de datos, su "reconocer" inmediato devolvería 404.
