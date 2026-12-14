# Guía de pruebas

Cómo levanto Rush Order en local y lo pruebo de punta a punta: infraestructura, API, webapp de
cliente, app de escritorio y tests. La sigo en Windows 11 con Docker Desktop, en Git Bash y en
PowerShell; en Linux y macOS valen los comandos de Git Bash.

## 0. Requisitos

| Herramienta | Versión | Para qué |
|---|---|---|
| .NET SDK | 10.0 (fijado en `global.json`) | API, escritorio, tests |
| Node.js | 20 LTS | Webapp. Con Node 24 los tests unitarios de la webapp fallan (`AbortSignal`) |
| Docker Desktop | Compose 2.x | PostgreSQL, Redis, pgAdmin, MailHog y los tests de integración |
| Git | con Git Bash en Windows | Clonar y ejecutar los `.sh` |

**En Windows**, los scripts `.sh` los ejecuto desde Git Bash. En PowerShell, `bash` es el de WSL,
que no ve Docker Desktop salvo que su integración con WSL esté activada. En Windows PowerShell 5.1,
`curl` es un alias de `Invoke-WebRequest`: uso `curl.exe`.

```bash
git clone https://github.com/nleceguic/rush-order.git
cd rush-order
```

## 1. Infraestructura

Git Bash:

```bash
cp .env.example .env
bash infrastructure/docker/start-dev.sh
```

El script arranca PostgreSQL, Redis, pgAdmin y MailHog, espera a que todos estén sanos (un minuto
la primera vez) y dice dónde escucha cada uno:

| Servicio | Dónde |
|---|---|
| PostgreSQL | `localhost:5432`, base `rushorder_dev`, usuario `rushorder` / `rushorder_dev_pass` |
| Redis | `localhost:6379` |
| pgAdmin | http://localhost:5050 (`admin@rushorder.dev` / `admin`) |
| MailHog | http://localhost:8025 (SMTP en `localhost:1025`) |

Los puertos están en `.env`. Si otro proyecto ya usa uno (por ejemplo el 5432), lo cambio ahí y
arranco la API con `Database__ConnectionString` apuntando al nuevo. Los contenedores se llaman
siempre `rushorder_*`, así que no puede haber dos copias del entorno a la vez.

Para empezar de cero (borra los volúmenes):

```bash
bash infrastructure/docker/reset-dev.sh
```

## 2. API

Igual en Git Bash y en PowerShell:

```bash
cd backend/src/RushOrder.API
dotnet run
```

`dotnet run` usa el perfil de `launchSettings.json`, que ya pone `Development` y escucha en
http://localhost:5143. Al arrancar aplica las migraciones pendientes y siembra el restaurante
"El Rincón del Chef" con su carta, mesas, personal y unos pedidos de ejemplo; no hace falta
`dotnet ef`.

```bash
curl.exe http://localhost:5143/health
```

Swagger: http://localhost:5143/swagger

| Rol | Email | Contraseña |
|---|---|---|
| Propietario | `owner@demo.com` | `Demo1234!` |
| Encargado | `manager@demo.com` | `Demo1234!` |
| Camarero | `waiter@demo.com` | `Demo1234!` |
| Cocina | `kitchen@demo.com` | `Demo1234!` |
| Administrador de la plataforma | `admin@rushorder.app` | `Admin1234!` |

En el escritorio todo el personal sembrado entra con el PIN `1234`.

Tres mesas tienen siempre el mismo código QR: Mesa 1 `DEMOTABLE001`, Mesa 10 `DEMOTABLE010` y
Mesa 13 `DEMOTABLE013`. El resto cambia en cada siembra; están en la tabla `tables` (columna
`QrCode`).

Lo que no hace falta para arrancar y se configura en `appsettings.Development.json` (o con
variables de entorno como `Stripe__SecretKey`):

- **Pagos con tarjeta**: claves de test de Stripe en `Stripe:SecretKey`, `Stripe:PublishableKey`
  y `Stripe:WebhookSecret`, y los webhooks reenviados con
  `stripe listen --forward-to localhost:5143/api/v1/payments/webhook`. Sin ellas se paga en caja.
- **Aviso de pedido listo**: `WebPush:Subject`, `WebPush:PublicKey` y `WebPush:PrivateKey`. Las
  genero con `docker run --rm node:20-alpine npx -y web-push generate-vapid-keys`. Sin ellas la
  webapp explica que el aviso no está disponible.
- **Correos** (contraseña olvidada, recibos): van a MailHog, ya configurado.

## 3. Webapp de cliente

```bash
cd pwa
cp .env.example .env
npm install
npm run dev
```

http://localhost:5173 abre la carta de la Mesa 1 (`DEMOTABLE001`, el valor de
`VITE_RESTAURANT_ID` en `.env`). Otra mesa: http://localhost:5173/menu/DEMOTABLE010. La primera
carga puede tardar unos segundos mientras Vite prepara las dependencias. Las fotos de la carta
del seed vienen de loremflickr y a veces no cargan.

## 4. App de escritorio

```bash
dotnet run --project desktop/src/RushOrder.Desktop.Avalonia
```

Habla con la API de `ApiBaseUrl` en `appsettings.json` (`http://localhost:5143`). Para otra:
`--ApiBaseUrl http://otra:5143` o la variable `RUSHORDER_ApiBaseUrl`. Una variable de entorno
gana a los ficheros también en la app instalada: si la dejo puesta, la app instalada deja de
hablar con la demo.

1. **Emparejar.** La primera vez entro con `owner@demo.com` / `Demo1234!` y le doy un nombre al
   terminal.
2. **Turno.** Elijo a una persona y escribo `1234`. Propietario y encargado van a Inicio, el
   camarero a Mesas y cocina a Cocina a pantalla completa.
3. **Pantallas.** Inicio, Mesas, Pedidos, Cocina, Carta y Ajustes. En Ajustes están el volumen y
   las pantallas en las que suena un pedido nuevo.

El emparejamiento, la cola sin conexión y los registros están en `%LOCALAPPDATA%\RushOrder` (o
`~/.local/share/RushOrder`). La app instalada usa la misma carpeta: para probar desde el código
sin tocarla, uso otra.

Git Bash:

```bash
RUSHORDER_DataDirectory="$TEMP/rush-dev" dotnet run --project desktop/src/RushOrder.Desktop.Avalonia
```

PowerShell:

```powershell
$env:RUSHORDER_DataDirectory = "$env:TEMP\rush-dev"
dotnet run --project desktop/src/RushOrder.Desktop.Avalonia
```

### 4.1 Instalador y actualizaciones

`desktop/pack.sh 0.9.0 feed` (en Git Bash) genera en `feed/` el instalador del sistema en el que
se ejecuta: `RushOrderDesktop-win-Setup.exe` o `RushOrderDesktop.AppImage`. En Linux necesita
`squashfs-tools` y `zstd`.

Para probar una actualización sin publicar nada:

1. `desktop/pack.sh 0.9.0 feed` e instalo `feed/RushOrderDesktop-win-Setup.exe`.
2. `desktop/pack.sh 0.9.1 feed`, en la misma carpeta.
3. Abro la app instalada con `RUSHORDER_Updates__Source` apuntando a `feed`. El registro dice
   "Version 0.9.1 is ready and will be installed when the shift ends".
4. Empiezo un turno y lo cierro (o espero a que se cierre por inactividad): la app se cierra,
   instala la 0.9.1 y vuelve a abrirse emparejada.

Para desinstalar: *Configuración → Aplicaciones → Rush Order*. La carpeta de datos se queda.

## 5. Tests

```bash
# Domain y Application, sin Docker
dotnet test rush-order.sln -c Release --filter "FullyQualifiedName!~IntegrationTests"

# Todo, con los de integración: Testcontainers levanta Postgres y Redis propios (Docker en marcha)
dotnet test rush-order.sln -c Release

# Webapp: unitarios (Node 20), lint y tipos
cd pwa
npm run test:ci
npm run lint
npm run type-check
```

Con Node 24 instalado, los unitarios de la webapp los paso en un contenedor de Node 20 (Git Bash):

```bash
MSYS_NO_PATHCONV=1 docker run --rm -v "$PWD:/app" -v rush-pwa-node20-modules:/app/node_modules \
  -w /app node:20 sh -c "npm ci && npx vitest run"
```

End to end (Playwright, un móvil de 390 × 844 en Chromium y WebKit) contra un build de
producción y la API local. Git Bash, desde `pwa/`:

```bash
npm run build
API_PROXY_TARGET=http://localhost:5143 npx vite preview --port 4173 &
BASE_URL=http://localhost:4173 API_BASE_URL=http://localhost:5143 \
  npx playwright test --config=tests/e2e/playwright.config.ts --project=chromium --project=webkit
```

PowerShell, desde `pwa/`:

```powershell
npm run build
$env:API_PROXY_TARGET = "http://localhost:5143"
Start-Process npx.cmd -ArgumentList "vite preview --port 4173" -NoNewWindow
$env:BASE_URL = "http://localhost:4173"; $env:API_BASE_URL = "http://localhost:5143"
npx playwright test --config=tests/e2e/playwright.config.ts --project=chromium --project=webkit
```

Para que los recorridos vayan a toda velocidad arranco la API con `DisableRateLimit=true`. Las
pruebas de pago necesitan Stripe configurado (sección 2); sin él salen como omitidas.

Carga (k6, Git Bash), con la API en marcha:

```bash
load-testing/run-load-tests.sh local menu-load
```

Escenarios: `menu-load`, `order-flow`, `dashboard-load`, `spike-test` o `all`. Contra un entorno
con límites de peticiones se mide el limitador, no la aplicación: lo explica la cabecera del
script.

## 6. Recorrido a mano

Con la API, la webapp y el escritorio en marcha:

1. **Pedido.** En la webapp, abro una mesa, pido dos platos con una nota y lo envío. Se abre el
   seguimiento del pedido.
2. **Sala.** En el escritorio, el pedido aparece al momento en Inicio, en Pedidos (Nuevos) y en
   Cocina, con su pitido.
3. **Cocina.** "Listo" en Cocina: el seguimiento de la webapp pasa a "Listo". Si activé el aviso
   en el seguimiento y la API tiene las claves de push, llega la notificación.
4. **Servir.** "Marcar servido" en Pedidos. Desde el seguimiento pido otra ronda.
5. **Cuenta.** "Pedir la cuenta" en la webapp: la mesa sale como "Pide la cuenta" en Mesas.
6. **Pago.** Pago a partes iguales entre dos; el segundo comensal entra por el QR y pulsa "Ver la
   cuenta de la mesa". Sin Stripe, cobro desde Pedidos con "Cobrar la mesa" y saco el ticket con
   "Ver ticket en PDF".
7. **Limpieza.** La mesa queda "Por limpiar"; desde su detalle en Mesas, "Marcar limpia".

## 7. Cosas que conviene saber

- **Aviso de pedido listo.** En iPhone solo llega si la webapp está añadida a la pantalla de
  inicio; la propia pantalla de seguimiento lo explica. Brave no se suscribe hasta activar en
  `brave://settings/privacy` los servicios de Google para la mensajería push. En incógnito no
  funciona en ningún navegador.
- **Impresoras virtuales.** "Imprimir prueba" manda los tickets en bruto (ESC/POS), pensados
  para una impresora térmica. Una impresora virtual como "Microsoft Print to PDF" deja un PDF
  vacío; para un PDF del ticket está "Ver ticket en PDF".
- **Límites de peticiones.** La API limita por usuario y por mesa. Con los recorridos
  automáticos los quito con `DisableRateLimit=true`.

## 8. Checklist

- [ ] `start-dev.sh` termina con todos los servicios sanos
- [ ] La API arranca, migra y siembra; `/health` responde 200
- [ ] La webapp abre la carta de la Mesa 1
- [ ] El escritorio se empareja y entra con PIN
- [ ] Un pedido de la webapp llega al escritorio en tiempo real y el seguimiento sigue a cocina
- [ ] `dotnet test rush-order.sln -c Release` en verde con Docker en marcha
- [ ] `npm run test:ci`, `npm run lint` y `npm run type-check` en verde en `pwa/`
