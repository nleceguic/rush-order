# P20 · Mesas — plan

Decisiones (confirmadas con el usuario 2026-12-10): todo el backend en esta rama; seed demo como el mockup; mover deja la mesa origen Por limpiar; comensales se piden al abrir mesa.

## Backend
1. Domain
   - `TableShape { Square, Round }`; Table: Shape, Width, Height (unidades de plano = px a zoom 1), GuestCount, OccupiedSince, WaiterId.
   - Entrar en Occupied fija OccupiedSince; salir limpia GuestCount/OccupiedSince/WaiterId.
   - `Open(guests, waiterId)` desde Free/Reserved; `MarkClean()` Cleaning→Free; `TakeOverFrom(source)` target Free→Occupied, source→Cleaning; `SetLayout(x,y,w,h,shape)`.
   - `Order.MoveToTable`, `TableServiceRequest.MoveToTable`, `Reservation.AssignTable`.
2. Application/API
   - POST /tables/{id}/open {guestCount}; POST /tables/{id}/clean; POST /tables/{id}/move {targetTableId}; PUT /tables/layout (bulk, Owner/Manager/Admin).
   - GET /tables/{id}/summary (staff): guests, since, waiter, open orders with lines, total, bill requested.
   - Floor plan DTO + Shape, Width, Height, GuestCount, OccupiedSince, BillRequested, NextReservationAt.
   - CreateOrder occupies a Free table.
   - Open from Reserved seats the table's assigned reservation.
3. Migration + seeder (Salón 12 tablas como el mockup, Terraza, Barra; estados de ejemplo).

## Desktop
- Core: TablesApiClient (floorplan, summary, open, clean, move, layout).
- TablesViewModel (zonas, leyenda, cabecera, selección, edición, tiempo real), TableItemViewModel, TableDetailViewModel.
- FloorPlanCanvas control (posiciones, zoom/pan, drag/resize en edición, teclado).
- Dialogs: abrir mesa (comensales), mover mesa (elegir mesa libre).
- Rutas: Ver pedido/Cobrar/Añadir platos → Routes.Orders con id de pedido.
