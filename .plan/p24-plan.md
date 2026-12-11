# P24 · Offline, impresión y ajustes — plan

Decisiones (usuario, 2026-12-11): ticket = factura simplificada con serie correlativa por restaurante y año (T-2026-000123); diseño aprobado. Ejecución en esta sesión, sin subagentes. Fuera: VeriFactu, rectificativas, cobro sin red.

Reglas: test primero; commits pequeños en inglés sin atribución a IA; nada de referencias a tareas en código; textos de interfaz en español; colores solo de tokens; 44/56 px.

## 1. API — pedidos idempotentes
- `CreateOrderCommand.RequestId` (Guid?) → `Order.ClientRequestId`, índice único (TenantId, ClientRequestId). Repetirlo devuelve el pedido ya creado; dos simultáneos, también.
- Solo el personal lo usa. Tests de aplicación e integración: repetido, simultáneo, otro tenant.
## 2. API — datos fiscales y tickets
- Restaurant: LegalName, TaxId, FiscalAddress. GET/PUT restaurants/{id}/fiscal (ver: Owner/Manager; editar: Owner). NIF/CIF/NIE validado.
- Tabla de series (restaurante, año, último) con bloqueo de fila y RLS. Payment.TicketNumber/TicketIssuedAt; se asigna en la misma transacción que completa el cobro (caja y Stripe). Sin datos fiscales, sin número.
- GET payments/{id}/ticket (JSON) y /ticket.pdf. TillPaymentDto + TicketNumber. IVA sin propina.
- Tests: correlativo, cobros simultáneos sin huecos ni repetidos, cambio de año, división, sin NIF, otro tenant.
## 3. API — terminales y carta
- PATCH terminals/{id} (nombre). Carta con opciones en una llamada si no existe ya.
## 4. Escritorio — cola (Core/Offline)
- OfflineStore (SQLite): operaciones y caché por restaurante. OfflineQueue: encolar, enviar en orden por pedido, reintentos, conflicto. OrderGateway: lo que usan las pantallas en vez de OrdersApiClient para crear y cambiar estado.
- Error de transporte con la API caída → se encola con el mismo id. 5xx/429 → reintento con espera. Rechazo → conflicto, detiene solo ese pedido.
- Estado ya alcanzado o superado → se da por hecho. Cambios del mismo pedido se envían paso a paso según el estado del servidor.
- Tests: orden, reintento, duplicado, conflicto, reinicio de la app.
## 5. Escritorio — pantallas sin red
- Caché de tablero, mesas, carta y cocina + cambios pendientes encima. Barra lateral «Sin conexión · N cambios pendientes». Turno sin cierre por inactividad sin red. Diálogo de conflicto.
## 6. Escritorio — impresión (Core/Printing)
- EscPosBuilder (cp858, 32/48 columnas), KitchenTicket/ReceiptTicket, IPrinterTransport (winspool, CUPS, TCP 9100), PrintService. Comanda al enviar a cocina, ticket al cobrar, PDF si no hay impresora. Tests de bytes.
## 7. Escritorio — Ajustes
- Terminal, impresoras, datos fiscales, cocina, versión.
## 8. Verificación
- Suites completas; app real con API propia (5144) y BD aparte: cortar, crear, servir, reconectar, comparar BD; receptor TCP 9100 y PDF.
