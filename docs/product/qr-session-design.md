# Diseño: sesión anónima QR → menú → pedido

Diseño implementado y vigente, salvo el punto 0, que cuenta cómo estaba antes. Un comensal sin cuenta escanea el QR de su mesa,
recibe un token de sesión firmado y con él pide, añade rondas, consulta el
estado y paga. Todo funciona con Row-Level Security activo, conectando a
PostgreSQL con el rol `rushorder_app`, que no puede saltarse las políticas.

## 0. Punto de partida

El README daba por roto el pedido anónimo por la comprobación de tenant en
`CreateOrderCommandHandler`. No era exacto: el handler ya tomaba el tenant de
la mesa y existía un test de integración que creaba un pedido sin JWT. Ese
test pasaba porque la API se conectaba a PostgreSQL como propietario de las
tablas, y el propietario ignora RLS.

Reproduje el flujo con Testcontainers conectando como `rushorder_app`
(`AnonymousQrOrderFlowTests`) y falló en el primer paso:

- `GET /api/v1/qr/{qrCode}` devolvía 404. Para resolver un QR hay que leer
  `tables` antes de conocer el tenant, y RLS no devuelve ninguna fila sin
  `app.current_tenant_id`.
- `rushorder_app` no tenía permisos sobre las tablas creadas después de la
  migración de RLS (`categories`, `refresh_tokens`, `order_ratings`,
  `promotions` y otras).
- `GET /api/v1/orders/{id}` exigía JWT por el `[Authorize]` heredado de
  `ApiController`, así que un comensal anónimo nunca pudo ver su pedido.
- `PrepTimeRepository` abría conexiones Dapper sin fijar el tenant; en una
  conexión reutilizada del pool la variable vale `''` y el cast `::uuid` de
  la política falla con `22P02`.

## 1. Token de sesión de mesa

`IJwtTokenService.GenerateQrSessionToken(Table)` lo emite al resolver un QR
válido. Usa la misma clave RSA, algoritmo `RS256`, issuer y audience que los
tokens de staff.

| Claim | Valor | Por qué |
|---|---|---|
| `tid` | `table.TenantId` | `CurrentTenantService` ya lee el tenant de aquí, y con él el interceptor fija `app.current_tenant_id`: RLS sigue aplicando. |
| `table_id` | `table.Id` | La mesa a la que da acceso la sesión. |
| `restaurant_id` | `table.RestaurantId` | Contexto para handlers y logs sin otra consulta. |
| `qr_fp` | 16 primeros hex de SHA-256 del código QR | Permite revocar al regenerar el QR (§5) sin guardar el código en el token. |
| `token_use` | `qr_session` | Separa este token de los de staff. No lleva rol, así que `[Authorize(Roles = …)]` lo rechaza. |
| `jti`, `iat`, `exp` | estándar | — |

No lleva `sub`, email ni ningún identificador de persona o dispositivo.

**Vida: 30 minutos** (`Jwt:QrSessionTokenExpirationMinutes`). La PWA lo
renueva sola mientras el comensal sigue en la mesa (§3), así que una comida
larga no nota la caducidad, y un token copiado fuera del local deja de servir
en media hora.

## 2. Rutas protegidas

La política `TableSessionOrStaff` acepta un token de sesión de mesa o un JWT
de staff con rol. La política por defecto, que aplica el `[Authorize]` de
`ApiController`, rechaza los tokens de sesión salvo en las acciones que
declaran `TableSessionOrStaff`; así un token de mesa no abre por accidente
ningún endpoint de staff.

| Endpoint | Acceso del comensal |
|---|---|
| `POST /orders` | Sólo para la mesa de su token; otra mesa → 403. Con límite de pedidos (§6). |
| `POST /orders/{id}/items` | Sólo pedidos de su mesa; si no → 404. |
| `GET /orders/{id}` | Sólo pedidos de su mesa; si no → 404. |
| `POST /orders/{id}/rating` | Sólo pedidos de su mesa. Antes era `[AllowAnonymous]` sin comprobación. |
| `GET /orders/{id}/tracking`, `PUT` y `DELETE /orders/{id}/push-subscription` | Sólo pedidos de su mesa; si no → 404. |
| `GET /tables/{id}/orders/active`, `/bill` y `/service-requests`, `POST /tables/{id}/bill/payments` | Sólo su mesa. |
| `GET /payments/bill/{paymentId}`, `POST …/cancel` y `…/receipt` | Sólo pagos de su mesa. |
| `POST /service-requests` | Sólo para la mesa de su token; otra mesa → 403. Ver [avisos de mesa](table-service-requests.md). |
| Resto de `/orders`, `/tables` y `/payments` | Staff, salvo `GET /payments/config` y el webhook de Stripe, que son públicos. |

La comprobación de mesa está en los handlers (`IQrSessionContext.CanAccessTable`).
El aislamiento entre tenants lo dan RLS y el filtro global de EF: un token de
otro tenant no ve los pedidos de este.

Los 401 llevan un `code` en el cuerpo ProblemDetails que la PWA interpreta:
`token_missing`, `token_expired`, `token_invalid`, `qr_session_revoked`. Los
429 llevan `rate_limited` y `Retry-After`.

`GET /qr/{qrCode}` responde con `Cache-Control: no-store`, porque ahora
incluye el token.

## 3. Caducidad en la PWA

- `useQRSession` guarda el token de la respuesta del QR en
  `tableSessionStore` (sessionStorage, como el carrito) y lo renueva dos
  minutos antes de que caduque llamando otra vez a `GET /qr/{qrCode}` con el
  código de la URL.
- El cliente HTTP envía ese token en las rutas de pedidos y pagos. Si una
  devuelve 401, renueva una vez y reintenta la petición. Las renovaciones
  simultáneas comparten una sola llamada.
- Si la renovación devuelve 404, el código ya no existe: la PWA pide escanear
  el QR que hay ahora en la mesa. Un fallo de red no termina la sesión.
- Tras 30 minutos sin interacción (aviso a los 25) la sesión termina y la
  PWA lo explica con un botón para volver a la carta.
- La pantalla de sesión terminada está traducida a `es`, `ca`, `en` y `fr`,
  no muestra errores técnicos y recuerda que el carrito sigue guardado.

## 4. Compatibilidad hacia atrás

Frontend y backend se despliegan juntos. Una pestaña abierta con la PWA
anterior recibe 401 `token_missing` en su siguiente pedido; al recargar,
`GET /qr` le da un token. No hace falta código de migración.

## 5. Regenerar el QR revoca las sesiones

Regenerar el QR de una mesa invalida las sesiones emitidas con el código
anterior. Al validar un token de sesión, `QrSessionValidator` lee el código
actual de la mesa y compara su huella con `qr_fp`; si no coincide, 401
`qr_session_revoked`. Cuesta una consulta por petición con token de mesa, y
lo acepto porque regenerar el QR es la única herramienta que tiene el
restaurante si alguien fotografía el código y pide desde fuera.

Para quien sigue sentado en la mesa, el efecto es escanear el sticker nuevo.

## 6. Límite de pedidos

`POST /orders` está limitado por mesa, no por token: renovar la sesión no
reinicia la cuenta. Por defecto, 10 pedidos cada 15 minutos
(`QrSession:OrderPermitLimit`, `QrSession:OrderWindowMinutes`). Los pedidos
de staff no tienen límite. El rate limiter va después de la autenticación
para poder leer `table_id`.

## 7. Base de datos y RLS

- La migración `AddQrTableResolver` concede a `rushorder_app` permisos sobre
  todas las tablas y secuencias, también las futuras (`ALTER DEFAULT
  PRIVILEGES`).
- Crea `resolve_table_by_qr_code(text)`, `SECURITY DEFINER`, que devuelve
  sólo tenant, restaurante y mesa de un código. Es la única lectura sin
  tenant; después el handler fija el tenant (`ICurrentTenantService.BindTenant`)
  y el resto de lecturas pasan por RLS.
- `TenantConnection` abre conexiones Dapper con el tenant fijado; la usan
  `PrepTimeRepository` y `QrSessionValidator`.
- Los tests de integración de esta parte (`RlsApiFactory`) migran como
  propietario y ejecutan la API como `rushorder_app`.

## 8. Fuera de alcance

- **RLS en el resto de la API.** Ya no queda fuera: la API sirve las peticiones
  como `rushorder_app` y la suite de integración corre así. Las migraciones, la
  siembra, el reinicio de la demo y el panel de administración usan una
  conexión de propietario aparte. Cómo se resolvió
  cada caso que leía sin tenant está en `docs/deployment.md` («Row-Level
  Security: la API como `rushorder_app`»). En local, sin
  `Database:MigrationConnectionString`, la API sigue conectando como
  propietario.
- **Seguimiento en tiempo real.** Ya no queda fuera: `OrderTrackingHub` admite
  conexiones anónimas, pero para recibir los cambios de una mesa hay que
  conectar con su token de sesión (`JoinTableAsync`).
- **Caché del menú.** Tras regenerar un QR, el menú cacheado con el código
  anterior puede servirse unos segundos más; no permite pedir.
- **Cancelación por el comensal.** `Cancel` sigue siendo sólo para staff.
- La PWA no usa el `trackingToken` que devuelve `POST /orders`; el hub lo sigue
  aceptando en `JoinOrderTrackingAsync`.
