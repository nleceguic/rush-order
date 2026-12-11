# P23 · Carta — plan

Decisiones (usuario, 2026-12-11): fotos en disco de la API tras IImageStorage (volumen); el Manager también elimina; subir el stock desde 0 reactiva el plato; diseño aprobado. Ejecución en esta sesión, sin subagentes.

## 1. API — categorías y productos (test primero)
- Category.IsHidden + migración; SetHidden. Carta pública sin ocultas ni eliminadas; pedido de comensal a plato oculto rechazado, el del personal no.
- PUT categories/order; IsHidden en CategoryDto y UpdateCategory.
- ProductSummaryDto + tags, alérgenos, stock. UpdateProduct: categoría, vaciar descripción/foto. POST products/{id}/duplicate (con opciones, no disponible). DELETE para Manager.
- PATCH availability con valor deseado (sin cuerpo sigue invirtiendo). PUT stock con null = sin control; 0→n reactiva.
## 2. API — fotos
- IImageStorage/disco, POST menu/images (jpg/png/webp por contenido, 5 MB, Owner/Manager), servir con nosniff y caché; volumen en compose.prod.
## 3. Tiempo real
- MenuChanged tras commit a RestaurantGroup y MenuGroup + invalidar caché; carta pública sin caché de navegador; PWA: invalidar consulta.
## 4. Escritorio
- MenuApiClient, hub client, MenuViewModel + ProductEditorViewModel, MenuView; ruta Carta; tests.
## 5. Verificación
- build, tests backend/escritorio/PWA; app real: crear, editar, agotar en PWA sin recargar, reiniciar API.
