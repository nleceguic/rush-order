# Pendiente

Revisado el 2026-12-11. Lo resuelto se ha quitado de la lista.

## Decisiones

- [ ] Roles en masculino para todos; el mockup usa «Encargada» o «Camarera» según la persona (hoy no se guarda ese dato).
- [ ] Avatares en color neutro: los colores por persona del mockup no son tokens.
- [ ] Pantalla de PIN: espaciado algo menor que en el mockup para caber en 1280 × 800.
- [ ] Mesas: botón de 56 px (mockup 48), fondo con token existente, sin rótulo «Ventanal» ni zona discontinua de la barra.

## Sin probar a mano

- [ ] AppImage en un escritorio Linux real con FUSE (probado en contenedor con extracción).
- [ ] Linux: terminal (permisos 0600), Inicio, Pedidos y Cocina con su sonido.
- [ ] MFA con una cuenta real al emparejar.
- [ ] Comparación con la maqueta píxel a píxel.
- [ ] Cancelar un pedido y dividir a partes iguales en la app real.
- [ ] Teclado bump físico.
- [ ] Reinicio nocturno de la demo en producción: el 2026-12-14 después de las 04:00, `bin/rush logs api --since 12h | grep -i "demo reset"` debe mostrar «Demo reset complete» y, en la webapp, solo los pedidos de ejemplo.

## Para otra tarea

- [x] P23 (Carta): activar el control de stock de un plato (hoy solo por SQL o seed).
- [ ] P24: botón «Imprimir ticket» y factura con CIF.

## Pendiente

- [ ] Una pantalla de cocina que nunca sale no se actualiza: solo instala al pulsar «Salir».
- [ ] Escritorio: asignar mesa a una reserva (la API ya lo permite, falta la pantalla).
- [ ] Escritorio: asignar camarero a un pedido; parpadeo de la barra de tareas al llegar uno.
- [ ] Escritorio: los diálogos oscurecen la pantalla pero no la barra lateral.
- [ ] PWA: una cuenta de 0 € no se puede cerrar desde el móvil (en caja sí).
- [ ] El tope de 300 peticiones por minuto es por usuario: si un mismo usuario abre turno en varios terminales, lo comparten.
