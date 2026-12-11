# P21 · Pedidos y cobro — plan

Decisiones (confirmadas con el usuario 2026-12-10): Cobrar = cuenta de la mesa (todas las rondas sin pagar); el pedido de sala entra en Nuevos; el camarero quita líneas pero no cancela; no se llega a Pagado por cambio de estado.

## Backend
1. GET /orders/board: abiertos, comensales, origen, líneas, notas, importe, último cambio, retraso, pagado.
2. POST /tables/{id}/bill/till-payments: efectivo/tarjeta, todo/igual/platos, propina, requestId idempotente, expectedAmount. Mismo TableBill + LockBill.
3. TableBillDto + TaxAmount y TaxRate.
4. Reglas: PATCH status rechaza Paid, y Cancelled si no es encargado; RemoveItem para Waiter, solo Pending/Confirmed, no la última, no con pagos; Cancel no con pagos; Refund de caja no llama a Stripe.

## Escritorio
- Core: clientes de pedidos (board, historial, items, cancelar), carta con opciones, cuenta/cobro.
- OrdersViewModel (tablero, filtro, tiempo real, parámetros "new" / id), OrderCardViewModel.
- Diálogos: detalle + cancelar, nuevo pedido/añadir platos, cobro. Ticket desactivado hasta P24.
- Navegación repetida con otro parámetro.

## Verificación
Tests dominio/app/integración/escritorio; dos ciclos reales (PWA y sala) contra la BD.
