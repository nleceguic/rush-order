# Guía de pruebas — Rush Order (de 0 a 100)

Guía paso a paso para levantar y probar el proyecto completo: infraestructura, backend
(.NET 10), PWA de cliente (React), app de escritorio (Avalonia, Windows y Linux), y toda la batería de tests
automatizados. Está escrita a partir del estado real del código a día de hoy — incluye una
sección de **problemas conocidos** al final con los huecos reales que existen entre módulos,
para que no pierdas tiempo pensando que algo que falla es culpa tuya.

---

## 0. Requisitos previos

| Herramienta | Versión | Para qué |
|---|---|---|
| .NET SDK | 10.0 | Backend, desktop, tests |
| Node.js | 20 LTS | PWA, E2E |
| npm | 10+ | PWA, E2E |
| Docker + Docker Compose | 24+ / 2.x | Postgres, Redis, pgAdmin, MailHog, integration tests |
| Git | — | — |
| k6 | opcional | Load testing (`load-testing/`) |
| Visual Studio 2026, Rider o `dotnet` CLI | — | Compilar y depurar la app de escritorio (Windows o Linux) |

Herramienta de EF Core (para migraciones manuales, normalmente no hace falta — ver §2):

```bash
dotnet tool install --global dotnet-ef
```

---

## 1. Infraestructura (Postgres, Redis, pgAdmin, MailHog)

```bash
cp .env.example .env
bash infrastructure/docker/start-dev.sh
```

Esto levanta **todos** los servicios definidos en `infrastructure/docker/docker-compose.yml`,
incluido un contenedor `api` dockerizado. Para desarrollo normal es más cómodo correr el
backend directamente con `dotnet run` (hot reload, debugging) en vez del contenedor — si
haces eso, para el contenedor `api` para evitar que ambos compitan por el puerto 5143:

```bash
docker stop rushorder_api
```

Verifica que están arriba:

| Servicio | URL |
|---|---|
| PostgreSQL | `localhost:5432` (`rushorder` / `rushorder_dev_pass`) |
| Redis | `localhost:6379` |
| pgAdmin | http://localhost:5050 (`admin@rushorder.local` / `admin`) |
| MailHog (UI de correos capturados) | http://localhost:8025 |

Para reiniciar todo desde cero (borra volúmenes):

```bash
bash infrastructure/docker/reset-dev.sh
```

---

## 2. Backend (.NET 10 API)

```bash
cd backend/src/RushOrder.API
dotnet run
```

**La primera vez que arranca, el backend hace TODO solo** — no hace falta correr
`dotnet ef database update` a mano. `DatabaseInitializer` (un `IHostedService`) al arrancar:

1. Aplica todas las migraciones pendientes (`Database.MigrateAsync`).
2. Siembra datos de desarrollo (`DatabaseSeeder.SeedDevelopmentDataAsync`) — un restaurante
   demo completo, usuarios, mesas, productos y pedidos de ejemplo.

Mira la consola: deberías ver `Applying N pending migration(s)` seguido de
`Development seed complete`. Si el arranque falla aquí, revisa que Postgres esté accesible
(`docker ps`, `.env`) — el hosted service relanza la excepción a propósito para no dejar
arrancar la app con un esquema roto.

> ⚠️ Dos de las migraciones (`AddRecommendationsAndExperiments` y
> `AddDemandForecastingAndKitchenTracking`) se escribieron a mano porque `dotnet ef migrations
> add` no pudo ejecutarse en el entorno donde se generaron (bloqueo de Windows al cargar por
> reflexión el DLL recién compilado). El primer arranque en tu máquina es la primera
> verificación real de que aplican sin errores — si algo falla ahí, es lo primero a mirar.

Verifica que el API responde:

```bash
curl http://localhost:5143/health
curl http://localhost:5143/health/detailed   # Postgres, Redis, Service Bus (si está configurado)
```

Swagger: http://localhost:5143/swagger

### Credenciales sembradas (restaurante demo "El Rincón del Chef")

| Rol | Email | Password |
|---|---|---|
| Owner | `owner@demo.com` | `Demo1234!` |
| Manager | `manager@demo.com` | `Demo1234!` |
| Waiter | `waiter@demo.com` | `Demo1234!` |
| Kitchen | `kitchen@demo.com` | `Demo1234!` |
| Admin de plataforma (tenant "Rush Order System") | `admin@rushorder.app` | `Admin1234!` |

El seed también crea 15 mesas (3 zonas × 5 mesas), 20 productos en 4 categorías, y 5 pedidos
de ejemplo en distintos estados (Pending/Confirmed/Preparing/Ready/Paid).

### Obtener el `restaurantId` y un QR de mesa reales

Ni el `restaurantId` ni el código QR de cada mesa son fijos — se generan como GUID/código
aleatorio en el momento del seed. Para obtenerlos:

1. Inicia sesión como owner:
   ```bash
   curl -X POST http://localhost:5143/api/v1/auth/login \
     -H "Content-Type: application/json" \
     -d '{"email":"owner@demo.com","password":"Demo1234!"}'
   ```
   Copia el `accessToken` de la respuesta (si `requiresMfa` es `false`, que lo será por defecto).

2. Con ese token, pide el listado de restaurantes/mesas del tenant (o consulta directamente
   en pgAdmin → `rushorder_dev` → tabla `restaurants` / tabla `tables`, columnas `Id` /
   `QrCode`). La vía más rápida en desarrollo es SQL directo en pgAdmin:
   ```sql
   SELECT r."Id" AS restaurant_id, t."Name", t."QrCode"
   FROM restaurants r JOIN tables t ON t."RestaurantId" = r."Id";
   ```

Guarda un `restaurant_id` y un `QrCode` — los necesitas para la PWA (§3) y para probar
endpoints como `/api/v1/menu/public/{qrCode}` o `/api/v1/analytics/demand-forecast?restaurantId=...`.

### Configuración opcional (se degradan solas si no las rellenas)

Estas integraciones externas no bloquean el arranque — si faltan, el servicio correspondiente
simplemente no hace nada (con un warning en el log):

- **Stripe** (`appsettings.Development.json` → `Stripe:SecretKey`): pon tus claves de test
  (`sk_test_...`) si vas a probar pagos.
- **SendGrid** (`SendGrid:ApiKey`, no está en `appsettings.Development.json` por defecto —
  añádela tú si quieres probar el email semanal de insights, ver §6.7): sin clave, el envío
  se salta con un warning en el log.
- **Correo transaccional (reset de contraseña, recibos, etc.)**: usa MailHog por SMTP en
  desarrollo (ya configurado) — ábrelo en http://localhost:8025 para ver los correos.
- **date.nager.at** (festivos para la previsión de demanda): API pública sin clave, requiere
  acceso a internet saliente; si no hay red, el motor de previsión simplemente no aplica el
  multiplicador de festivos.

---

## 3. PWA de cliente (React + Vite)

```bash
cd pwa
cp .env.example .env
npm install
```

Edita `.env`:

```
VITE_API_URL=http://localhost:5143/api
VITE_RESTAURANT_ID=<el QrCode de una mesa que sacaste en el paso 2 — ver "Problemas conocidos" §7.1>
VITE_STRIPE_PUBLISHABLE_KEY=pk_test_...   # opcional, solo si vas a probar pagos
```

```bash
npm run dev
```

Abre http://localhost:5173 — esto carga la ruta `/` (`MenuPage`, el menú de fallback), que usa
`VITE_RESTAURANT_ID` como si fuera un código QR de mesa. **Por eso el valor correcto ahí es un
`QrCode` de mesa, no el `restaurantId`** — ver §7.1.

---

## 4. App de escritorio (Avalonia — Windows y Linux)

```bash
dotnet run --project desktop/src/RushOrder.Desktop.Avalonia
```

Apunta a `ApiBaseUrl` de `appsettings.json` (`http://localhost:5143`). Para otra API:
`RUSHORDER_ApiBaseUrl=http://localhost:5144` o `--ApiBaseUrl http://localhost:5144`.

1. **Emparejar.** La primera vez pide emparejar el equipo como terminal: entra con
   `owner@demo.com` / `Demo1234!` y ponle un nombre.
2. **Turno.** Elige a una persona y escribe su PIN (`1234` para todo el personal del seed).
   Propietario y encargado van a **Inicio**, el camarero a **Mesas** y cocina a **Cocina** a
   pantalla completa.
3. Recorrido: **Inicio** → **Mesas** (plano, modo edición) → **Pedidos** (tablero y cobro) →
   **Cocina** → **Carta** → **Ajustes** (terminal, impresoras, datos fiscales y partidas).

Los datos del terminal (emparejamiento, cola sin conexión, registros) están en
`%LOCALAPPDATA%\RushOrder` o `~/.local/share/RushOrder`. Con `RUSHORDER_DataDirectory` se usa
otra carpeta, útil para probar sin tocar la de siempre.

### 4.1 Instalador y actualizaciones

`desktop/pack.sh 0.9.0 /tmp/feed` genera en `/tmp/feed` el instalador del sistema en el que se
ejecuta (`RushOrderDesktop-win-Setup.exe` o `RushOrderDesktop.AppImage`). En Linux necesita
`squashfs-tools` y `zstd`.

Para probar una actualización sin publicar nada:

1. `desktop/pack.sh 0.9.0 feed` e instala `feed/RushOrderDesktop-win-Setup.exe`.
2. `desktop/pack.sh 0.9.1 feed` (misma carpeta).
3. Abre la app instalada con `RUSHORDER_Updates__Source` apuntando a la carpeta `feed`.
   El registro dice "Version 0.9.1 is ready and will be installed when the shift ends".
4. Empieza un turno: la app sigue en la 0.9.0. Cierra el turno (o espera a que se cierre por
   inactividad): se cierra, instala la 0.9.1 y vuelve a abrirse con el terminal emparejado.

Para desinstalar en Windows: *Configuración → Aplicaciones → Rush Order*. Desinstalar no borra
la carpeta de datos del terminal.

---

## 5. Tests automatizados

### 5.1 Backend — unitarios (no requieren Docker)

```bash
cd backend/tests/RushOrder.Domain.Tests      && dotnet test
cd backend/tests/RushOrder.Application.Tests && dotnet test
```

### 5.2 Backend — integración (requiere Docker — usa Testcontainers)

```bash
cd backend/tests/RushOrder.API.IntegrationTests
dotnet test
```

Esto levanta contenedores Postgres/Redis efímeros por sesión de test (Testcontainers) y los
resetea entre tests con Respawn — no toca tu Postgres de desarrollo del §1. **Actualmente esto
no funciona así en la práctica — ver §7.7.**

### 5.3 PWA — unitarios (Vitest)

```bash
cd pwa
npm run test:ci
```

### 5.4 E2E (Playwright)

Hay dos suites (ver nota en §7.3 sobre por qué hay dos):

```bash
# Suite principal
cd e2e
npm install
npm run install:browsers
npm run test

# Smoke suite (la que corre en CI)
cd pwa
npx playwright install --with-deps chromium
npx playwright test tests/e2e/smoke.spec.ts
```

Necesitan el backend y la PWA corriendo (`dotnet run` + `npm run dev` en paralelo), o pásales
`BASE_URL`/variables de entorno apuntando a un entorno desplegado.

### 5.5 Load testing (k6)

```bash
cd load-testing
./run-load-tests.sh local menu-load
```

Requiere `k6` instalado y el backend corriendo en `http://localhost:5143`. Antes de correr
contra un entorno real (staging/producción), lee el aviso sobre el rate limiter en
`load-testing/run-load-tests.sh` — con concurrencia alta necesitas `DisableRateLimit=true` en
el backend o vas a medir el limitador, no la capacidad real de la app.

---

## 6. Recorrido manual guiado (lo importante — probar que la app funciona de verdad)

### 6.1 Flujo del cliente (PWA)

1. Con la PWA abierta en el `QrCode` correcto (§3), deberías ver el menú de "El Rincón del
   Chef" con sus 4 categorías y 20 productos.
2. Abre el detalle de un producto (p. ej. "Croquetas de jamón ibérico") → deberías ver la
   sección **"También te puede gustar"** con sugerencias.
3. Añade 2-3 productos al carrito. Abre el carrito → deberías ver **"¿Añadirías algo más?"**
   (solo aparece si te tocó la variante B del experimento A/B — es 50/50, prueba con otro
   fingerprint de dispositivo/navegador en incógnito si no te sale).
4. Avanza a "Revisar pedido" → si el carrito no tiene postre/bebida, deberías ver el banner de
   upselling ("¿Olvidaste el postre?" / "¿Algo para beber?").
5. Completa el pedido (pago en efectivo si no configuraste Stripe).
6. Deberías caer en la pantalla de tracking (`/tracking/:orderId`) con el estado en vivo.
7. Espera ~30s tras marcar el pedido como servido (desde el escritorio, ver 6.2) para que
   aparezca el `RatingSheet` y valóralo.

### 6.2 Flujo de sala/cocina (escritorio)

1. Empieza turno como **Miguel** (camarero) → **Pedidos** → el pedido que acabas de crear
   desde la PWA aparece en **Nuevos** en tiempo real (SignalR).
2. **Enviar a cocina**. En otro terminal, o en el mismo como **Lucía** (cocina), aparece en
   **Cocina**; **Listo** lo pasa a "Listos para servir" en Pedidos y al seguimiento de la PWA.
3. **Marcar servido** y **Cobrar**: la mesa pasa a "Por limpiar" en **Mesas**.
4. Como propietario, **Inicio** muestra el pedido en "Pedidos en curso" y en los indicadores.

### 6.3 Previsión de demanda

En **Inicio**, "Previsión de hoy" muestra lo previsto frente a lo vendido por hora. Con los
pedidos del seed no hay cuatro semanas de histórico, así que verás solo lo vendido y el aviso de
que aún no hay previsión: es lo esperado. El job `DemandForecastJob` corre a las 06:00 UTC.

---

## 7. Problemas conocidos (para no perder tiempo pensando que es cosa tuya)

Estos son huecos reales detectados durante el desarrollo — no son errores de tu setup.

### 7.1 El flujo de entrada por QR de la PWA no llega al backend real

`LandingPage.tsx` (la ruta `/menu/:qrToken`, pensada como entrada principal) llama a
`GET /v1/qr/:token`, que **no existe en ningún controller del backend**. La ruta de fallback
(`/`, `MenuPage.tsx`) sí funciona, pero solo si le pasas como `VITE_RESTAURANT_ID` el `QrCode`
de una **mesa** (no el `restaurantId` del restaurante) — es lo que se indica en §3.

### 7.2 Promociones: diseño mínimo (texto libre, sin segmentación)

`Promotion` (dominio + `PromotionDto`) es solo `Name` + `Description` — sin asociación a
productos/categorías, sin cupones ni reglas de descuento. Es una decisión de diseño deliberada
para la primera versión, a revisar más adelante si el negocio lo pide. `GetPublicMenuQueryHandler`
puebla `ActivePromotions` consultando `IPromotionRepository.GetActiveByRestaurantAsync`
(filtra por `IsActive` y por fecha actual dentro de `[StartDate, EndDate]`).

(Nota histórica: esta sección documentaba un supuesto bug de desenvuelto de envelope en
`useMenu.ts`/`usePromotions.ts` — se confirmó que el interceptor de axios ya desenvuelve
`{ status, data }` correctamente y no hacía falta ningún cambio ahí.)

### 7.3 Dos suites de Playwright redundantes

`e2e/` (raíz) y `pwa/tests/e2e/` tienen configuraciones de Playwright independientes que se
solapan parcialmente. No se consolidaron — corre la que necesites según §5.4.

### 7.4 Migraciones escritas a mano

`AddRecommendationsAndExperiments` y `AddDemandForecastingAndKitchenTracking` se escribieron
sin poder ejecutar `dotnet ef migrations add` (ver nota en §2). Si el backend no arranca la
primera vez por un error de migración, es el primer sitio a revisar — probablemente un tipo de
columna o un nombre de índice mal escrito a mano.

### 7.5 SignalR en vez de Web Push real para el aviso de mise en place

El aviso diario de las 08:00 ("hoy se espera vender...") no es una notificación push del
navegador: no hay PWA de encargado (solo la de cliente). Llega como evento SignalR al escritorio,
donde el encargado realmente trabaja, y se ve en el widget de alertas del Dashboard.

### 7.6 Confianza baja por defecto en la previsión de demanda

No es un bug: con pocos pedidos históricos (recién sembrado el proyecto), la previsión de
demanda va a mostrar confianza baja (🔴) en casi todos los productos, porque el algoritmo
necesita hasta 4 semanas de historial por franja horaria para tener confianza alta. Genera
pedidos de prueba repetidamente durante varios "días" (o edita `CreatedAt` directamente en la
tabla `orders` vía SQL) si quieres ver confianza media/alta.

### 7.7 `RushOrder.API.IntegrationTests` conecta a tu Postgres de desarrollo, no al contenedor

`dotnet test` en `API.IntegrationTests` falla hoy con `"No tables found... Consider
initializing the database and/or running migrations"` en cuanto tu Postgres de desarrollo del
§1 ya tiene las migraciones aplicadas (el caso normal tras seguir esta guía una vez).

Causa: `RushOrder.Infrastructure/DependencyInjection.cs` lee `Database:ConnectionString` de
forma **eager** (`var connectionString = configuration.GetSection(...)[...]`) en el momento en
que `AddInfrastructure` se registra en el contenedor de DI, en vez de leerlo de forma perezosa
dentro del lambda de `UseNpgsql`. `ApiFactory` (el `WebApplicationFactory` de los tests) inyecta
la cadena de conexión del contenedor Testcontainers vía `ConfigureAppConfiguration`, pero esa
fuente de configuración se añade **después** de que `Program.cs` ya llamó a `AddInfrastructure`
y capturó la cadena de conexión de `appsettings.Development.json` (tu Postgres real). El
`AppDbContext` de los tests termina apuntando a tu base de datos de desarrollo, no al contenedor
efímero — que por eso "ya tiene todo aplicado" y Respawn no encuentra nada que resetear en el
contenedor real.

No es un problema de versiones de paquetes NuGet (se investigó a fondo en la migración a
Central Package Management — ver `Directory.Packages.props` — que sí arregló un conflicto real
de ensamblados de EF Core, pero es un problema distinto). El fix es cambiar la lectura de la
cadena de conexión en `DependencyInjection.cs` a perezosa (leerla dentro del lambda de
`options.UseNpgsql(...)`, con acceso al `IConfiguration` inyectado en vez de una variable
capturada). Ese cambio todavía no está aplicado.

### 7.8 `pwa-installable.spec.ts` — el Service Worker no llegaba a registrarse contra el build de producción — **resuelto (2026-08-14)**

**Causa original y arreglo.** La página lanzaba un error de JavaScript no capturado que
interrumpía la ejecución del bundle antes de que `registerSW()` (`pwa/src/app/main.tsx:24`)
llegara a completar el registro:

```
PAGEERROR: Cannot read properties of undefined (reading 'useState')
    at http://localhost:5173/assets/vendor-misc-*.js:25:133
```

Resolviendo el sourcemap de ese chunk, la posición caía dentro de
`node_modules/use-sync-external-store/cjs/use-sync-external-store-shim.production.js:17` — el
shim que usa `zustand` para su hook de suscripción a store externo en React 18. Causa: el
`manualChunks` de `pwa/vite.config.ts` mandaba `zustand` al chunk `vendor-misc` mientras que
`react`/`react-dom` iban a `vendor-react`; `use-sync-external-store` necesita una referencia
viva a `React`, y al quedar en un chunk distinto esa referencia llegaba `undefined` al evaluarse
el chunk.

Arreglado moviendo `zustand` (y explícitamente `use-sync-external-store`) al chunk
`vendor-react` en `manualChunks`. Verificado con `npm run build` (el resto de chunks queda
exactamente igual en tamaño — solo `vendor-misc` baja ~7.3 kB y `vendor-react` sube lo mismo) y
con:

```bash
cd pwa
npm run build
npx vite preview --port 5173
npx playwright test --config=tests/e2e/playwright.config.ts pwa-installable.spec.ts --project=chromium
```

El `PAGEERROR` ya no aparece y el Service Worker registra correctamente.

**Dos problemas nuevos, distintos y sin relación con el bundling, quedaron al descubierto al
arreglar lo anterior** — antes ni siquiera se llegaba a ejecutar el código que los dispara,
porque la página se rompía antes. Ambos eran bugs en las aserciones del propio test, no del
producto, y también están **arreglados (2026-08-14)**:

- `Service Worker registers and becomes active` fallaba porque
  `expect(['activated', 'activating', 'installed']).toContain(swState.state)` recibía
  `swState.state === 'installing'` — un estado real y válido de Service Worker, capturado
  demasiado pronto: con un precache de 852 KiB es normal que el worker siga instalando justo
  tras `networkidle`. Arreglado con un sondeo (poll cada 250ms, hasta 15s) dentro del propio
  `page.evaluate` que espera a que el estado deje de ser `installing`/`unknown` antes de leerlo,
  en vez de ampliar la lista de estados aceptados.
- `beforeinstallprompt event is dispatchable` asumía que la app no debía suprimir el evento,
  pero `pwa/src/shared/hooks/usePwaInstall.ts:28` llama a `e.preventDefault()` **a propósito**,
  para diferir el prompt nativo y mostrar su propia UI (`PwaInstallBanner`, gateada por
  `usesCount >= REQUIRED_USES` y el cooldown de descarte). Renombrado a
  `beforeinstallprompt is intercepted to show the custom install banner` y reescrito para
  validar el comportamiento real: siembra `localStorage['pwa-uses'] = '1'` antes de navegar
  (para que este único mount cumpla `usesCount >= REQUIRED_USES`), confirma que el evento
  síntetico llega interceptado (`prevented === true`) y que `PwaInstallBanner` (`div[role=banner]`
  — se desambigua del `<header>` de la página, que también es un landmark `banner`) se hace
  visible.

Verificado con `npx playwright test --config=tests/e2e/playwright.config.ts
pwa-installable.spec.ts --project=chromium` en 4 ejecuciones consecutivas: **3/3 en las
cuatro**. No quedan issues pendientes en este spec.

### 7.9 `api-health.spec.ts` — el contenedor `rushorder_api` sigue sin arrancar (`ECONNRESET`)

Verificado que el contenedor **sigue roto de la misma forma** que durante la consolidación de
e2e (commit `3f49698`) — no se arregló en ningún otro punto de por medio. El contenedor
`rushorder_api` (definido en `infrastructure/docker/docker-compose.yml`, arranca con
`dotnet watch`) ya estaba levantado; su log real (`docker logs rushorder_api --tail 5`) es:

```
/app/src/RushOrder.Domain/Common/IDomainEvent.cs(5,33): error CS0246: The type or namespace name 'INotification' could not be found (are you missing a using directive or an assembly reference?) [/app/src/RushOrder.Domain/RushOrder.Domain.csproj]
dotnet watch ⏳ Waiting for a file to change before restarting dotnet...
```

Con el contenedor en ese estado, `npx playwright test --config=tests/e2e/playwright.config.ts
api-health.spec.ts` falla las 2 pruebas con `apiRequestContext.get: read ECONNRESET` contra
`http://localhost:5143` — el proceso dentro del contenedor nunca llega a escuchar en el puerto
porque el build previo a `dotnet watch` no compila.

Causa localizada con precisión: el volumen anónimo `obj` de `RushOrder.Domain` dentro del
contenedor (el código fuente se monta en vivo desde el host vía
`../../backend/src:/app/src`, pero `/app/src/RushOrder.Domain/obj` es un volumen anónimo
aislado del host — ver la sección `api.volumes` en `docker-compose.yml`) tiene cacheado un
`project.assets.json` que resuelve `MediatR` a la versión **0.1.0** — un paquete placeholder
histórico sin un `INotification` utilizable — mientras que `Directory.Packages.props` fija
`MediatR` en `12.5.0`. Esa versión correcta **sí** está descargada en el caché global de NuGet
del contenedor (`/root/.nuget/packages/mediatr/12.5.0`, comprobado con `docker exec`), pero el
volumen `obj` nunca se volvió a restaurar contra ella tras la migración a Central Package
Management: `dotnet watch` recompila en cada cambio de archivo, pero no fuerza un
`dotnet restore`, así que el volumen se quedó apuntando indefinidamente a la resolución vieja.

El arreglo más probable es invalidar ese volumen (`docker compose down -v` seguido de
`docker compose up --build`, o un `dotnet restore` forzado dentro del contenedor). Todavía no
está aplicado.

---

## 8. Checklist rápido

- [ ] `docker compose` arriba (Postgres/Redis/pgAdmin/MailHog)
- [ ] Backend arranca, aplica migraciones y siembra datos sin errores
- [ ] `curl http://localhost:5143/health` → 200
- [ ] Login con `owner@demo.com` devuelve un `accessToken`
- [ ] PWA carga el menú demo (con el `QrCode` correcto, no el `restaurantId`)
- [ ] Se puede completar un pedido de principio a fin desde la PWA
- [ ] El pedido aparece en tiempo real en Pedidos del escritorio
- [ ] Cambiar el estado del pedido en el escritorio se refleja en el tracking de la PWA
- [ ] `dotnet test` pasa en `Domain.Tests` y `Application.Tests`
- [ ] `dotnet test` pasa en `API.IntegrationTests` (con Docker arriba)
- [ ] `npm run test:ci` pasa en `pwa/`
- [ ] Inicio carga sus bloques sin error en el escritorio
