# Rush Order — de lo que hay a la v1.0

Plan de trabajo para terminar Rush Order a partir del repositorio tal y como está hoy en GitHub. Son 30 prompts para Claude Code, en orden, cada uno con su alcance y su criterio de "hecho".

Esta carpeta es local: no se versiona.

---

## Cómo usarlo

1. Descomprime el paquete en la raíz del repo (`D:\Portfolio\rush-order`). Tiene que quedar así:

   ```
   rush-order/
   └── .plan/
       ├── README.md          ← este archivo
       ├── CLAUDE.md          ← reglas del proyecto para Claude Code (P00 lo copia a la raíz)
       ├── brand/logo-256.png
       └── mockups/*.dc.html  ← las pantallas diseñadas (escritorio + webapp)
   ```

2. Lanza **P00** antes que nada. Deja el repo preparado y hace que `.plan/` y `CLAUDE.md` nunca entren en git.
3. **Un prompt por sesión.** Abre Claude Code en la raíz, pega el prompt y, al acabar, ejecuta `/clear` antes del siguiente.
4. Cada prompt trabaja en **su propia rama** y no hace push ni merge. Tú revisas el diff, pruebas y haces el squash merge a `main`.
5. Respeta el orden de la tabla. Los que no dependen entre sí están marcados y se pueden hacer en paralelo con worktrees.
6. Si Claude Code se para porque algo no cuadra con el código, es lo correcto: resuélvelo y vuelve a lanzar el prompt.
7. Los prompts grandes (P04, P06, P16, P20, P21, P26) también funcionan como punto de partida para tu flujo de spec → plan → TDD. Guarda la spec y el plan dentro de `.plan/`, no en `docs/`.

**Antes de P07** necesitas el logo original en vector. Ponlo en `.plan/brand/logo.svg`; en el paquete solo va un PNG de 256 px recortado de una captura, que no sirve para iconos de app.

---

## Qué significa "100 %" (v1.0)

**Entra en la v1.0:**

- **Webapp del cliente:** QR → entrada → carta → detalle → carrito → enviar a cocina → seguimiento en tiempo real → pedir otra ronda → llamar al camarero → pedir la cuenta → pagar con Stripe (modo test) entera, a partes iguales o por platos, con propina.
- **App de escritorio (Avalonia 12, Windows y Linux):** acceso por PIN, Inicio, Mesas, Pedidos con cobro, Cocina (KDS), Carta (disponibilidad, precio, stock), ajustes mínimos (terminal e impresora), cola offline, ticket ESC/POS, instalador con actualizaciones.
- **Backend en .NET 10** con pedido anónimo por QR que funciona de verdad, avisos de mesa y login por PIN.
- **Un único sistema visual** (`design/tokens.json`) del que salen la PWA y el escritorio.
- **Demo pública** en el VPS con HTTPS y datos que se reinician cada noche.
- **README honesto**, capturas reales de las dos apps, vídeo de 90 s y release `v1.0.0` con instaladores.

**Se queda fuera de la v1.0** (oculto en la navegación y apuntado en el roadmap): gestión completa de reservas (el widget de solo lectura del Inicio sí entra), Informes, recomendaciones con ML, panel de administración de la plataforma y suscripciones (el backend se queda como está, sin pantallas nuevas) y despliegue en Azure (el Terraform se conserva como alternativa documentada).

---

## Orden y dependencias

| # | Prompt | Depende de | Paralelo con |
|---|---|---|---|
| P00 | Preparar el repo | — | — |
| P01 | Limpieza del repo público | P00 | P02 |
| P02 | Bug del IVA + primeros tests de la PWA | P00 | P01 |
| P03 | Migración a .NET 10 | P01 | — |
| P04 | Pedido anónimo por QR con sesión firmada | P03 | — |
| P05 | Avisos de mesa: camarero y cuenta | P04 | P06 |
| P06 | Terminales y acceso por PIN | P03 | P05 |
| P07 | Marca y tokens compartidos | P01 | P03–P06 |
| P08 | PWA: base técnica | P07 | — |
| P09 | PWA: entrada por QR | P08, P04 | P10 |
| P10 | PWA: carta | P08 | P09 |
| P11 | PWA: detalle de plato | P10 | — |
| P12 | PWA: tu pedido | P11, P04 | — |
| P13 | PWA: seguimiento | P12, P05 | — |
| P14 | PWA: la cuenta y el pago | P13 | — |
| P15 | PWA: calidad, accesibilidad y tests | P14 | — |
| P16 | Escritorio: base Avalonia 12 | P03, P07 | P08–P15 |
| P17 | Escritorio: tema y controles | P16 | — |
| P18 | Escritorio: acceso por PIN y estructura | P17, P06 | — |
| P19 | Escritorio: Inicio | P18 | P20, P22, P23 |
| P20 | Escritorio: Mesas | P18, P05 | P19, P22, P23 |
| P21 | Escritorio: Pedidos y cobro | P20 | — |
| P22 | Escritorio: Cocina (KDS) | P18 | P19, P20, P23 |
| P23 | Escritorio: Carta | P18 | P19, P20, P22 |
| P24 | Escritorio: offline, impresión y ajustes | P21, P22 | — |
| P25 | Escritorio: instalador, adiós WinForms, CI | P24 | — |
| P26 | Despliegue en el VPS | P15, P25 | — |
| P27 | Entrega continua y demo pública | P26 | — |
| P28 | Prueba de punta a punta | P27 | — |
| P29 | README final y release v1.0.0 | P28 | — |

Después de P29 queda la [lista manual](#lo-que-no-hace-claude-code).

---

## Fase 0 — Preparación

### P00 · Preparar el repo

```text
Rama: p00-setup

Es la primera sesión en este repo. Prepara el entorno de trabajo:

1. Copia .plan/CLAUDE.md a ./CLAUDE.md.
2. Añade estas líneas a .git/info/exclude (no a .gitignore, para que no aparezcan en el repo público):
   .plan/
   CLAUDE.md
   Comprueba con `git status` que ninguno de los dos aparece como archivo nuevo.
3. Verifica el estado de partida y anótalo en .plan/baseline.md (archivo local):
   - versión de .NET SDK instalada y la que fija global.json
   - `dotnet build rush-order.sln -c Release`: resultado y advertencias relevantes
   - tests sin integración: cuántos pasan y cuántos fallan
   - tests de integración (con Docker en marcha): resultado
   - en pwa/: npm ci, lint, type-check, test:ci y build: resultado de cada uno
   - qué proyectos de desktop/ compilan en esta máquina
   - rama por defecto y si quedan referencias a "master" en workflows o docs
4. No cambies código en esta tarea. Si algo no compila, apúntalo en baseline.md con el error exacto.

Hecho cuando: CLAUDE.md está en la raíz y excluido, .plan/ está excluido y baseline.md describe el estado real del repo. No hay commits.
```

---

## Fase 1 — Higiene y bugs rápidos

### P01 · Limpieza del repo público

```text
Rama: p01-repo-cleanup

El repo es mi portfolio y tiene restos del proceso de trabajo que no deben ser públicos. Límpialo:

1. Mueve fuera de git (git rm --cached + copia a .plan/archive/) estas carpetas:
   - docs/superpowers/
   - pwa/.design-sync/
   Deja los archivos copiados en .plan/archive/ para que yo los conserve en local.
2. Busca en todo el código (C#, AXAML, TS/TSX, YAML, MD) comentarios que hablen de tareas, planes o fases ("Task 6/7", "found during Task 7 implementation review", "per the plan"…). Reescríbelos para explicar el porqué técnico, o bórralos si no aportan nada. Enséñame la lista de archivos tocados.
3. En README.md, reescribe en primera persona y con tono humano las frases que narran cómo se escribió el documento ("outside the tooling available for this pass", "confirmed while writing this README", "Steps 1–3 above were run against this exact repository to produce this README"…). No cambies todavía el contenido técnico: el README completo se rehace en P29.
4. Corrige las incoherencias objetivas del README y de .github/: la rama es main (no master), y el puerto de la API tiene que ser uno solo en README, launchSettings y clientes. Usa el de launchSettings.json y dime cuál es.
5. Revisa docs/design-system.md: describe el sistema antiguo (Rush Red, Poppins, WinForms). Bórralo; P07 crea el nuevo.
6. Revisa los mensajes de commit del historial buscando atribuciones a IA. No reescribas el historial: solo dime si hay alguno.

Hecho cuando: ninguna de esas carpetas está versionada, no quedan comentarios de proceso, el README no tiene frases de narrador, main es la única rama mencionada y el build y los tests siguen como en baseline.md.
```

### P02 · Bug del IVA y primeros tests de la PWA

```text
Rama: p02-vat-fix

Hay un bug fiscal visible en las capturas del README: el carrito muestra "IVA (0.1%)" y calcula 0,01 € de IVA sobre 8,50 €.

Causa: el backend guarda Restaurant.TaxRate y Order.TaxRate como fracción (0.10 = 10 %), validado entre 0 y 1. pwa/src/features/cart/components/PriceSummary.tsx lo trata como porcentaje: calcula vatRate / (100 + vatRate) y muestra {vatRate}%.

1. Decide un único contrato: la API envía siempre la fracción (vatRate: 0.10). Mantén el nombre del campo y documéntalo en el tipo TypeScript.
2. Extrae el cálculo a una función pura en pwa/src/shared/utils/ (por ejemplo, computeVatBreakdown(totalInclVat, vatRate) → { base, vat, total }) con redondeo a céntimos que cuadre: base + vat === total.
3. PriceSummary usa esa función y muestra el porcentaje formateado según el locale ("10 %").
4. Busca el mismo error en el resto del sistema: recibo PDF (QuestPDF), app de escritorio WinForms y Avalonia, exportaciones a Excel y emails. Corrige lo que esté en código vivo; en WinForms solo apúntalo.
5. Tests unitarios con Vitest para la función: 10 %, 21 %, 0 %, totales con decimales difíciles (8,50 · 21,00 · 34,50 · 0,01) y descuento por puntos. Son los primeros tests unitarios de la PWA: deja configurado lo necesario (Testing Library incluido) para que los siguientes prompts añadan más.
6. Un test en el backend que fije que GetTableByQrCode devuelve la fracción.

Hecho cuando: con un pedido de 21,00 € al 10 % se ve "Base imponible 19,09 € · IVA (10 %) 1,91 € · Total 21,00 €", los tests nuevos pasan y npm run test:ci ejecuta tests de verdad.
```

---

## Fase 2 — Plataforma y backend

### P03 · Migración a .NET 10

```text
Rama: p03-dotnet10

.NET 8 y .NET 9 dejaron de tener soporte el 10 de noviembre de 2026. Migra toda la solución a .NET 10 (LTS hasta noviembre de 2028).

1. global.json → SDK 10.0.x con rollForward latestFeature.
2. Todos los proyectos a net10.0. Excepciones:
   - RushOrder.Desktop (WinForms legacy): net10.0-windows, solo para que siga compilando hasta P25.
   - RushOrder.Desktop.Avalonia: déjalo como está; lo migra P16.
3. Directory.Packages.props: EF Core, Npgsql.EntityFrameworkCore.PostgreSQL, ASP.NET Core y Microsoft.Extensions.* a la 10.x. Actualiza el resto de paquetes solo si es necesario para compilar o si tienen vulnerabilidades conocidas (dotnet list package --vulnerable).
4. Aplica los cambios incompatibles de ASP.NET Core 10 y EF Core 10 que afecten al código. Si EF Core genera cambios en el modelo, crea una migración y explica por qué.
5. Dockerfiles (raíz, backend/) → imágenes mcr.microsoft.com/dotnet/sdk:10.0 y aspnet:10.0.
6. Workflows de .github/: setup-dotnet con 10.0.x y cualquier ruta o versión fija que cambie.
7. README: badges y tabla de stack a .NET 10. Quita la nota de "EF Core 9 runs on .NET 8".

Hecho cuando: la solución compila sin advertencias nuevas, pasan todos los tests (también los de integración con Docker), la API arranca, aplica migraciones, siembra el tenant demo y /health responde 200 dentro del contenedor de producción.
```

### P04 · Pedido anónimo por QR con sesión firmada

```text
Rama: p04-qr-session

El caso de uso principal es que un cliente sin cuenta escanea el QR de la mesa y pide. El README dice que hoy está bloqueado por la comprobación de tenant al crear el pedido, pero OrdersController ya tiene [AllowAnonymous]. Primero averigua la verdad y luego déjalo bien.

1. Escribe un test de integración (Testcontainers, Postgres con RLS activo) que reproduzca el flujo de un cliente anónimo:
   GET de la mesa por su código QR → GET de la carta pública → POST de un pedido sin JWT → GET del estado del pedido.
   Ejecútalo contra el código actual e infórmame del resultado exacto (qué falla y dónde: CreateOrderCommand, RLS, interceptor de tenant…).
2. Implementa el diseño de docs/product/qr-session-design.md. Léelo entero antes de empezar. Si alguna decisión del documento choca con el código actual, para y pregúntame. Puntos mínimos:
   - Al resolver un QR válido, el backend emite un token de sesión de mesa firmado, de vida corta, con tenant, restaurante y mesa.
   - Las rutas públicas de cliente (pedido, rondas, estado, pago, avisos) exigen ese token y fijan el contexto de tenant a partir de él, de forma que RLS siga aplicándose.
   - Regenerar el QR de una mesa invalida las sesiones anteriores.
   - Límite de peticiones por sesión en la creación de pedidos.
3. PWA: useQRSession guarda el token, lo renueva y lo envía. Si la sesión caduca, la PWA pide volver a escanear con un mensaje claro, sin errores técnicos.
4. Tests: el test del punto 1 pasa; un token de otra mesa o de otro tenant no sirve; un token caducado devuelve 401 con un código de error que la PWA entiende.
5. Actualiza la sección del roadmap del README: esto ya no es trabajo futuro.

Hecho cuando: el flujo anónimo completo funciona contra Postgres con RLS, en local y en los tests de integración.
```

### P05 · Avisos de mesa: llamar al camarero y pedir la cuenta

```text
Rama: p05-table-requests

La webapp tiene "Llamar al camarero" y "Pedir la cuenta" (mockups .plan/mockups/PwaLanding y PwaTracking). La app de escritorio los muestra en "Requiere atención" del Inicio (Main) y como estado "Pide la cuenta" en Mesas (Tables). Hoy no existe nada de esto en el backend.

1. Dominio: entidad TableServiceRequest (TenantEntity) con mesa, tipo (CallWaiter, RequestBill), estado (Pending, Acknowledged, Resolved), fechas y quién lo atendió. La transición de estados vive en la entidad.
2. Aplicación: comandos para crear (cliente, con token de sesión de mesa de P04), reconocer y resolver (personal), y una query de pendientes por restaurante. No se permite más de un aviso pendiente del mismo tipo por mesa; repetirlo devuelve el existente.
3. Infraestructura: tabla con RLS como el resto, migración, y eventos SignalR en RestaurantHub: ServiceRequestCreated, ServiceRequestUpdated. El cliente recibe la actualización por OrderTrackingHub o el canal que ya use para su mesa.
4. Cobrar la mesa resuelve automáticamente su aviso RequestBill pendiente.
5. API: endpoints REST con la misma convención que el resto (/api/v1/...), documentados en Swagger.
6. Tests de dominio, de aplicación y uno de integración del flujo completo.

Hecho cuando: un cliente anónimo crea un aviso, el personal lo recibe por SignalR, lo reconoce, el cliente ve el cambio y cobrar la mesa cierra el aviso de cuenta.
```

### P06 · Terminales y acceso por PIN

```text
Rama: p06-pin-login

La app de escritorio se usa en terminales compartidos del restaurante. El acceso diseñado (.plan/mockups/Login.dc.html) es: el terminal muestra al personal del restaurante, eliges tu perfil y metes un PIN de 4 cifras. Hoy solo existe login con email, contraseña y MFA.

1. Emparejar el terminal: un Owner o Manager con sesión normal (email + contraseña + MFA) registra el terminal con un nombre ("Sala 1", "Cocina"). El backend devuelve un token de terminal largo y aleatorio. En base de datos solo se guarda su hash. Se puede listar y revocar. El token de terminal solo permite pedir la lista de personal y hacer login por PIN.
2. Lista de personal para un terminal emparejado: id, nombre visible, iniciales y rol de los usuarios activos del restaurante con PIN configurado.
3. Login por PIN: token de terminal + userId + PIN → los mismos access y refresh token que el login normal, con el rol del usuario. El PIN (4 a 6 cifras) se guarda con BCrypt. Bloqueo de 5 minutos tras 5 intentos fallidos por usuario y terminal. Los errores no revelan si el usuario existe.
4. Gestión de PIN: un usuario cambia su PIN con su sesión; Owner o Manager pueden restablecer el de otro.
5. Seed del tenant demo: terminal "Sala 1" emparejado y PIN 1234 para owner, manager, waiter y kitchen. Escribe el token de terminal demo en la salida del log de arranque solo en Development.
6. El login por email y contraseña sigue funcionando igual (el enlace "Entrar con email y contraseña" del mockup).
7. Tests: emparejamiento, revocación, PIN correcto e incorrecto, bloqueo, terminal de otro tenant, token revocado.

Hecho cuando: con el token de terminal demo puedo listar el personal y obtener un JWT con PIN 1234 desde Swagger, y todos los tests pasan.
```

---

## Fase 3 — Sistema visual compartido

### P07 · Marca y tokens compartidos

```text
Rama: p07-design-tokens

La marca cambia: el color principal pasa del Rush Red #E63946 al naranja del logo (#E37821). La tipografía pasa de Poppins a Inter, con JetBrains Mono para cifras, horas e identificadores. La referencia visual completa está en .plan/mockups/Tokens.dc.html y en el resto de mockups.

1. Crea design/tokens.json con estos grupos y valores (extrae de los mockups cualquier valor que falte, sin inventar):

   brand: ember #E37821 · on-ember #1A1206 · ember-text (sobre claro) #A8520F · ember-link (sobre oscuro) #F5A15C · ember-active-dark #2A1D12 · ember-soft-light #FFF6EE · ember-ring #FBD9BA · ember-tint #FDEBD8 / on #8A4208
   dark: kitchen #0B0C0D · sidebar #111214 · bg #151618 · surface #1E2023 · surface-raised #26292D · surface-hover #2F3237 · border-subtle #2A2D31 · border #33373C · border-strong #3A3E44 · text #F2F2F0 · text-secondary #C9CDD2 · text-muted #A6ABB2 · text-faint #8A9098
   light: bg #F5F5F3 · surface #FFFFFF · border #E6E4E0 · border-strong #D9D6D1 · divider #EFEDEA · text #17181A · text-muted #5F646B · text-faint #6B7077 · image-placeholder #EFE9E2 · inverse #17181A
   state (fg/bg, tema oscuro): new #8CC4FF/#16283D · cooking #F2C94C/#352B10 · ready #6EE0A8/#123326 · served #C9CDD2/#2F3237 · late #FF8A8E/#3A1517 · booked #C4B5FD/#2A2540 · cleaning #B4B9C0/#2F3237 · ok-dot #4CC38A · danger-dot #FF6B70
   tag (fg/bg, tema claro): vegan #1F6B3A/#E5F4EA · popular #8A4208/#FDEBD8 · gluten-free #6B4E00/#FFF2C2 · allergen #7A3E00/#FFF1E0 (borde #F6D2A8)
   type: Inter 400/500/600/700, JetBrains Mono 500/600/700; tamaños 12 13 14 15 16 20 24 28 32 40 72
   space: escala de 4 px; radius: 6 10 12 14 16 999; touch: min 44, large 56

2. Style Dictionary (paquete en design/, con su propio package.json) genera:
   - pwa/src/shared/styles/tokens.css (variables CSS)
   - el tema de Tailwind que consume esas variables
   - desktop/src/RushOrder.Desktop.Avalonia/Styles/Tokens.axaml (Color, SolidColorBrush, Thickness, CornerRadius, x:Double)
   Los archivos generados llevan una cabecera "generated from design/tokens.json, do not edit". Añade un script `npm run tokens` y un paso de CI que falle si los generados no están al día.
3. Logo e iconos a partir de .plan/brand/logo.svg (si no existe, para y avísame):
   - design/brand/logo.svg (versionado)
   - PWA: favicon.svg, favicon.ico, apple-touch-icon 180, iconos del manifest 192 y 512, y 512 maskable con margen de seguridad. Actualiza el manifest de vite-plugin-pwa: theme_color #17181A, background_color #F5F5F3.
   - Escritorio: Assets/logo.png en 256 y 512 y app.ico multi-tamaño.
4. Fuentes: Inter y JetBrains Mono embebidas en el escritorio (Assets/Fonts, con sus licencias OFL) y servidas desde el propio bundle en la PWA (@fontsource). Quita Poppins de los dos lados.
5. Escribe docs/design-system.md nuevo y corto: principios (las 6 reglas del mockup Tokens), tabla de tokens generada o enlazada y cómo regenerar. Primera persona, sin relleno.

Hecho cuando: npm run tokens regenera los tres archivos sin diferencias, la PWA y el escritorio compilan usando los tokens y ya no quedan #E63946 ni Poppins en el código (salvo el historial).
```

---

## Fase 4 — Webapp del cliente

Reglas comunes de P09 a P14: la pantalla se construye a partir de su mockup en `.plan/mockups/`, con los tokens de P07, a 390 px de ancho y con `max-w-md mx-auto` en pantallas mayores. Todo texto va a i18next (es, ca, en, fr). Cada pantalla tiene sus estados de carga, vacío y error. Los botones y controles miden 44 px como mínimo. Las fotos de producto usan la imagen real si existe y, si no, el hueco neutro del mockup.

### P08 · PWA: base técnica

```text
Rama: p08-pwa-foundation

Prepara la PWA para las pantallas nuevas sin cambiar todavía su aspecto:

1. React 19 y react-dom 19, y las librerías que lo necesiten (react-i18next, @stripe/react-stripe-js, TanStack Query). Corrige lo que rompa.
2. Tailwind 4 con el tema de tokens de P07. Elimina tailwind.config.ts si ya no hace falta y quita la paleta rush-*. Sobrescribe el foco del plugin forms: anillo ember de 3 px (ember-ring) y borde ember.
3. Añade lucide-react (iconos), vaul (hojas inferiores con arrastre), y de Radix solo las primitivas Dialog, RadioGroup, Checkbox, Switch y Tabs.
4. Carrito en Zustand con persist (sessionStorage, con una clave por sesión de mesa), para que sobreviva a una recarga o a que el móvil se bloquee.
5. Componentes base en src/shared/components/, todos con estado focus-visible y probados con Vitest: Button (primary, secondary, ghost, danger; tamaños 44 y 56), IconButton (44, con aria-label obligatorio), Chip (tag y filtro), QuantityStepper, Sheet (sobre vaul), RadioCard, SegmentedControl, PriceRow, StatusDot.
6. Quita el bloqueo global de scroll de globals.css (html, body { overflow: hidden }) y resuélvelo dentro de cada pantalla. Comprueba que el zoom del navegador al 200 % funciona.
7. Elimina lo que quede sin uso: canvas-confetti si nada lo usa, react-window si la carta no lo necesita, y componentes huérfanos.

Hecho cuando: lint, type-check, tests y build pasan, la app arranca y las pantallas actuales funcionan igual.
```

### P09 · PWA: entrada por QR

```text
Rama: p09-pwa-landing

Rehaz la entrada por QR (/menu/:qrToken) siguiendo .plan/mockups/PwaLanding.dc.html:

- Bloque superior oscuro (inverse) con la mesa en una pastilla, el selector de idioma ES/CA/EN/FR (cambia i18next y se recuerda), "Bienvenido a", el nombre del restaurante y su descripción corta. Si el restaurante no tiene descripción, no se muestra la línea.
- Estado de la cocina con punto verde y "Cocina abierta hasta las HH:MM", calculado con el horario y la zona horaria del restaurante. Si está cerrada: punto gris, "Cocina cerrada · abre a las HH:MM", y el botón de pedir queda desactivado con explicación.
- Tres pasos numerados que explican cómo funciona.
- "Ver la carta y pedir" (primary 56) y "Llamar al camarero" (secondary), que crea el aviso de P05 y cambia a "Camarero avisado".
- Nota de alergias y "Funciona con Rush Order" con el logo pequeño.
- QR inválido o caducado: pantalla propia con "Este código ya no es válido" y la indicación de volver a escanear el de la mesa.

Si el backend no expone el horario de cocina o la descripción, añádelos al DTO público con su migración, y avísame en el informe.

Hecho cuando: la pantalla coincide con el mockup a 390 px, funcionan los cuatro idiomas y los estados abierta, cerrada, QR inválido y error de red.
```

### P10 · PWA: carta

```text
Rama: p10-pwa-menu

Rehaz la carta siguiendo .plan/mockups/PwaMenu.dc.html:

- Cabecera fija: volver, nombre del restaurante, "Mesa N · pides para N" y botón de búsqueda (abre la búsqueda que ya existe, con el estilo nuevo).
- Categorías en chips con scroll horizontal; la activa va en inverse. Al hacer scroll se activa la categoría visible (useCategoryScroll ya existe) y al pulsar un chip se salta a su sección.
- Filtros por dieta (Vegano, Sin gluten) y "Ocultar alérgenos…", que abre una hoja para marcar los alérgenos a excluir. Se recuerda durante la sesión.
- Tarjeta de producto: foto 96 × 96 (o hueco), tags, nombre, descripción en 2 líneas como mucho, precio y botón 44 px. El botón es "+" en ember y pasa a mostrar la cantidad en inverse cuando ya está en el carrito.
- Productos agotados: atenuados, con "Agotado" y sin botón. Se actualizan en directo por SignalR (ProductAvailabilityChanged ya existe).
- Barra flotante inferior en inverse cuando hay algo en el carrito: número de platos, "Ver pedido" y total. Abre el carrito (P12).
- Las promociones y el carrusel de recomendaciones que ya existen se mantienen si tienen datos, con el estilo nuevo.

Hecho cuando: coincide con el mockup, el scroll y los chips están sincronizados, los filtros funcionan y un producto agotado desde Swagger desaparece de la venta en menos de 2 s sin recargar.
```

### P11 · PWA: detalle de plato

```text
Rama: p11-pwa-product

Rehaz el detalle de producto siguiendo .plan/mockups/PwaProduct.dc.html, como hoja inferior (Sheet) que ocupa casi toda la pantalla:

- Foto arriba (240 px) con botón de cerrar de 44 px. Tag, nombre, descripción completa.
- Alérgenos con su nombre (nunca solo icono) en el estilo allergen.
- Opciones del producto si el modelo las tiene (ración, punto de la carne, extras con suplemento). Si el backend no tiene opciones de producto, para y explícame qué haría falta: no las simules.
- Nota para cocina (textarea, máximo 140 caracteres con contador).
- Pie fijo: QuantityStepper y "Añadir · precio total" (primary 56), que se recalcula con las opciones y la cantidad.
- Al añadir se cierra la hoja y aparece un toast breve; la barra del carrito se actualiza.
- La URL refleja el producto abierto, de modo que el botón atrás de Android cierra la hoja.

Hecho cuando: coincide con el mockup, el precio cuadra con cualquier combinación de opciones y es usable solo con teclado y con lector de pantalla (foco atrapado dentro de la hoja).
```

### P12 · PWA: tu pedido

```text
Rama: p12-pwa-cart

Rehaz el carrito siguiendo .plan/mockups/PwaCart.dc.html, sustituyendo los pasos actuales de CartFlow (cantidad de comensales, revisión) por una sola pantalla:

- Líneas con nombre, precio unitario y subtotal, y QuantityStepper. En cantidad 1 el botón "−" pasa a "×" (quitar), con deshacer en un toast.
- Nota para todo el pedido.
- "Va bien con tu pedido": recomendaciones de la API (pairing rules) que no estén ya en el carrito, con "+" directo. Si no hay, la sección no aparece.
- "¿Cuándo quieres pagar?": Al terminar / Ahora, desde el móvil (RadioCard). La segunda opción solo aparece si el restaurante tiene el pago online activado.
- Desglose con computeVatBreakdown de P02: base imponible, IVA (10 %) y total.
- Pie fijo con el botón primary 56, cuyo texto depende del pago: "Enviar a cocina · 21,00 €" o "Pagar y enviar · 21,00 €".
- Al enviar: pedido creado con el token de sesión de P04 y navegación a Seguimiento. Si falla, el carrito se conserva y se explica el error.
- Segunda ronda: si la mesa ya tiene un pedido abierto, el título es "Nueva ronda" y lo que se envía se añade a la cuenta de la mesa.
- El canje de puntos de fidelidad (PointsRedemption) solo aparece con un usuario identificado y queda dentro del desglose.

Hecho cuando: coincide con el mockup, la primera y la segunda ronda llegan a la API como corresponde, los importes cuadran y los tests de Vitest cubren el cálculo y la lógica de rondas.
```

### P13 · PWA: seguimiento

```text
Rama: p13-pwa-tracking

Rehaz el seguimiento siguiendo .plan/mockups/PwaTracking.dc.html:

- Bloque superior oscuro: número de pedido, mesa, hora de envío, estado actual con su color y su nombre, y un titular con el tiempo estimado ("Listo en unos 12 minutos"), que sale de la previsión de tiempos de cocina de la API. Si no hay estimación, el titular dice el estado sin inventar minutos. Barra de progreso de 4 tramos.
- Pasos: Recibido · En cocina · Listo para servir · En tu mesa, con la hora real de cada cambio. Mapea OrderStatus (Pending/Confirmed → Recibido, Preparing → En cocina, Ready → Listo, Served → En tu mesa).
- Todo llega por SignalR. Al reconectar se pide el estado completo para no perder cambios.
- "Avisarme cuando esté listo": interruptor que activa Web Push (usePushNotifications existe). En iOS sin la PWA instalada, explica cómo instalarla en vez de fallar en silencio.
- Resumen plegable del pedido con todas las rondas de la mesa.
- Acciones: "Pedir otra ronda" (a la carta), "Llamar al camarero" (aviso de P05, que muestra su estado) y "Pedir la cuenta" (primary 56, lleva a P14).
- La valoración (RatingSheet) aparece cuando el pedido pasa a Servido o tras pagar, nunca antes.

Hecho cuando: al cambiar el estado desde Swagger o desde el escritorio, la pantalla se actualiza en menos de 2 s, la notificación push llega en Android y Chrome de escritorio, y un corte de red de 30 s se recupera solo.
```

### P14 · PWA: la cuenta y el pago

```text
Rama: p14-pwa-payment

Rehaz el pago siguiendo .plan/mockups/PwaPay.dc.html:

- Cabecera con "La cuenta", la mesa, el número de rondas y el total de la mesa.
- SegmentedControl: Todo · A partes iguales · Por platos.
  - A partes iguales: número de personas (2 a 12). La cantidad por persona se redondea hacia arriba al céntimo y el último en pagar ajusta la diferencia. Usa CreateSplitPaymentCommand; si no cubre este caso, explícame qué cambias en el backend.
  - Por platos: lista con casillas. Lo que ya ha pagado otro comensal aparece marcado como pagado y no se puede seleccionar (estado del servidor, en tiempo real).
- Propina: Sin · 5 % · 10 % · Otra (importe libre con teclado numérico). La propina se envía separada del importe del pedido.
- Desglose: tu parte, propina y "Pagas tú".
- Botones: Stripe Express Checkout Element (Apple Pay o Google Pay según el dispositivo) y "Pagar con tarjeta" con Payment Element dentro de una hoja. Nada de formularios de tarjeta propios.
- Resultado: pantalla de éxito con importe y opción de recibo por email, o error con reintento. El webhook de Stripe es la fuente de verdad del estado; la PWA no da un pago por bueno hasta que la API lo confirma.
- Cuando la mesa queda pagada del todo, el aviso de cuenta se resuelve (P05) y la mesa pasa a "Por limpiar" en el escritorio.

Hecho cuando: con las tarjetas de prueba de Stripe funcionan pago completo, a partes iguales entre 3 y por platos entre 2 móviles a la vez, más un pago rechazado, y el estado del pago en la base de datos cuadra en todos los casos.
```

### P15 · PWA: calidad, accesibilidad y tests

```text
Rama: p15-pwa-quality

Repasa la webapp completa antes de darla por terminada:

1. Tests unitarios (Vitest + Testing Library) de: cálculos de precios, IVA, división de cuenta y propina, store del carrito, mapeo de estados del pedido, componentes base y pantallas en sus estados de carga, vacío y error.
2. Playwright: actualiza los specs existentes y añade el recorrido completo con la API de verdad (QR → carta → detalle → carrito → enviar → seguimiento → pagar con tarjeta de prueba), en viewport de 390 × 844 y en Chromium y WebKit.
3. Accesibilidad: axe sin violaciones serias en todas las pantallas, navegación entera con teclado, VoiceOver o TalkBack anuncian estados y precios, contraste AA, prefers-reduced-motion respetado.
4. Lighthouse CI (configuración ya existente): umbrales de 90 en Performance, Accessibility, Best Practices y PWA en la carta, en perfil móvil.
5. Offline: sin red, la carta ya visitada se puede consultar y el envío explica que no hay conexión; nunca se pierde el carrito.
6. Capturas para el README: entrada, carta, detalle, carrito, seguimiento y pago a 390 × 844, con el tenant demo y sin extensiones del navegador. Guárdalas en docs/screenshots/pwa-*.png y sustituye las antiguas.

Hecho cuando: todo lo anterior pasa en CI y las capturas nuevas están en el repo.
```

---

## Fase 5 — App de escritorio

Reglas comunes de P16 a P25: Avalonia 12 con MVVM (CommunityToolkit.Mvvm) y estilos desde `Tokens.axaml` y los ControlTheme de P17, sin colores sueltos. Todo dato remoto pasa por un servicio con estados Loading, Empty, Error y Offline, y la vista muestra cada uno. Nada de datos de ejemplo de reserva. WinForms se lee para portar comportamiento, nunca para copiar su UI.

### P16 · Escritorio: base Avalonia 12

```text
Rama: p16-avalonia-foundation

Deja RushOrder.Desktop.Avalonia como base sólida antes de construir pantallas:

1. Avalonia 12 (última 12.x estable) sobre net10.0, sin -windows, para que compile y arranque en Windows y en Linux. Sigue la guía oficial de migración de 11 a 12 y apunta en el informe los cambios incompatibles que te hayan afectado.
2. Arranque con Microsoft.Extensions.Hosting: inyección de dependencias, configuración por appsettings.json + appsettings.{Environment}.json + variables de entorno, y logging con Serilog a archivo rotativo en la carpeta de datos de la app.
3. Fuera las URLs hardcodeadas (ForecastDataService usa localhost:5143). Una sola opción ApiBaseUrl.
4. Cliente HTTP tipado por área (Auth, Orders, Tables, Menu, Analytics, Kitchen) con Microsoft.Extensions.Http.Resilience (reintentos, timeout, circuit breaker), cabecera Authorization y renovación del token con un único refresh en vuelo.
5. Mueve a RushOrder.Desktop.Core lo que no es UI: modelos, clientes HTTP, cliente SignalR (RestaurantHubClient ya está ahí) y almacenamiento local. El proyecto Avalonia queda solo con vistas, ViewModels y estilos.
6. Elimina los fallback a datos de ejemplo (MockDashboardData, MockForecastData y su uso en los ViewModels). WidgetViewModelBase expone el estado (Loading, Ready, Empty, Error, Offline) y un comando Retry.
7. Servicio de conectividad: estado de la API y de SignalR observable, que alimentará el indicador "En línea · Sincronizado hace N s" de la barra lateral.
8. Los tests existentes de Avalonia.Tests pasan, adaptados a los cambios. Configura Avalonia.Headless para tests de vista.

Hecho cuando: la app compila y arranca en Windows y en una máquina o contenedor Linux con X, sin la API muestra estados de error u offline en vez de números falsos, y todos los tests pasan.
```

### P17 · Escritorio: tema y controles

```text
Rama: p17-avalonia-theme

Construye el sistema visual del escritorio a partir de Tokens.axaml (P07) y .plan/mockups/Tokens.dc.html. Tema oscuro único en v1.0.

1. ControlTheme o estilos con clases para: Button (primary ember con texto on-ember, secondary con borde, ghost, danger; 44 y 56 de alto), botón de icono 44 × 44 con nombre accesible obligatorio, TextBox (foco ember), ComboBox, CheckBox, RadioButton tipo tarjeta, ToggleSwitch, SegmentedControl (ListBox con estilo), Badge de estado (punto + texto, con los 7 estados), Card, NavItem de la barra lateral (normal, hover, activo con fondo ember-active-dark e icono ember), Toast, diálogo modal y tabla de datos.
2. Iconos Lucide como StreamGeometry en Styles/Icons.axaml (solo los que se usan), con trazo 1.75 y un control Icon que los pinta.
3. Fuentes: Inter como fuente por defecto de la app y una clase "mono" con JetBrains Mono y números tabulares.
4. Página interna de catálogo (solo en Debug, con atajo de teclado) que enseña cada control en todos sus estados. Sirve para revisar y para tests de captura con Avalonia.Headless.
5. Contraste AA comprobado en cada combinación de texto y fondo usada.

Hecho cuando: el catálogo coincide con el mockup Tokens y los tests de captura del catálogo pasan.
```

### P18 · Escritorio: acceso por PIN y estructura

```text
Rama: p18-avalonia-shell

Construye el acceso y la estructura de navegación con .plan/mockups/Login.dc.html y Sidebar.dc.html, y el backend de P06.

1. Primer arranque del terminal: si no hay token de terminal guardado, pantalla de emparejamiento (email, contraseña, MFA si procede y nombre del terminal). El token se guarda cifrado con la protección de datos del sistema operativo (DPAPI en Windows, almacén equivalente o archivo con permisos restringidos en Linux).
2. Acceso (Login): panel izquierdo con logo, hora grande, fecha, restaurante y estado de conexión con el nombre del terminal. A la derecha "¿Quién empieza turno?", perfiles del personal (de la API), puntos del PIN y teclado de 3 × 4 con teclas de 64 px. El teclado físico también funciona. "Empezar turno" se activa con 4 cifras. Errores y bloqueo con mensajes claros. Enlace "Entrar con email y contraseña".
3. Tras entrar, cada rol va a su pantalla: Owner y Manager a Inicio, Waiter a Mesas, Kitchen a Cocina a pantalla completa y sin barra lateral.
4. Barra lateral según el mockup, con la navegación por rol de la v1.0:
   - Owner y Manager: Inicio, Mesas, Pedidos, Cocina, Carta, Ajustes. (Reservas e Informes del mockup se quedan fuera de la v1.0.)
   - Waiter: Mesas, Pedidos.
   Contadores en vivo (pedidos nuevos), estado de conexión, usuario con iniciales y rol, y botón de cerrar turno, que vuelve al acceso.
5. Cierre de turno automático tras N minutos sin actividad (configurable, 15 por defecto). Las pantallas de cocina no caducan.
6. La navegación conserva el estado de cada pantalla al ir y volver, y libera las suscripciones de SignalR al cerrar turno.
7. Tests de ViewModel: flujo de PIN, bloqueo, rutas por rol y caducidad del turno.

Hecho cuando: con el tenant demo puedo emparejar el terminal, entrar con cada rol con PIN 1234 y ver la navegación que le toca.
```

### P19 · Escritorio: Inicio

```text
Rama: p19-avalonia-home

Sustituye el Dashboard en rejilla de 3 × 2 y el Panel IA por la pantalla Inicio de .plan/mockups/Main.dc.html:

- Cabecera: "Inicio", fecha, turno (comida o cena según la hora y el horario del restaurante), hora, buscador (Ctrl+K: pedido, mesa o plato), campana de avisos y "Nuevo pedido".
- 4 indicadores: ventas de hoy (frente al mismo día de la semana anterior), pedidos activos (en cocina y listos), ocupación (mesas ocupadas / total) y ticket medio (frente a la media). Cifras de 32 px con números tabulares.
- Pedidos en curso: tabla con pedido, mesa, platos, estado (badge) y tiempo; en rojo si supera el objetivo de cocina. "Abrir tablero" lleva a Pedidos.
- Previsión de hoy: barras por hora previsto frente a real (LiveCharts2 o un control propio) y la sugerencia del día del motor de previsión.
- Columna derecha: Requiere atención (avisos de P05, retrasos y stock bajo, con acciones), Próximas reservas (solo lectura) y Ritmo de cocina.
- Todo se actualiza por SignalR y con un refresco periódico de respaldo sin parpadeos. Cada bloque tiene sus propios estados de carga, vacío y error.
- Elimina las vistas y los ViewModels del Dashboard antiguo y del Panel IA, y su ruta "panel-ia".

Si algún dato no existe en la API (comparativa semanal, objetivo de cocina, stock bajo), añade la query necesaria en Application con Dapper como el resto de la analítica, con tests, y dilo en el informe.

Hecho cuando: coincide con el mockup con datos reales del tenant demo, y un pedido creado desde la PWA aparece en "Pedidos en curso" y en los indicadores en menos de 2 s.
```

### P20 · Escritorio: Mesas

```text
Rama: p20-avalonia-tables

Construye Mesas siguiendo .plan/mockups/Tables.dc.html. Lee antes la versión WinForms (Views/Tables/*) y GetTableFloorPlanQuery.

- Cabecera con "N de M ocupadas · N reservas en la próxima hora" y zonas (Salón, Terraza, Barra) como SegmentedControl, sacadas de los datos.
- Leyenda con los 5 estados y su recuento: Libre (Free), Ocupada (Occupied), Pide la cuenta (Occupied con aviso RequestBill pendiente de P05), Reservada (Reserved) y Por limpiar (Cleaning).
- Plano con mesas cuadradas o redondas en su posición guardada, con número y dato secundario (tiempo sentada, hora de la reserva o capacidad). La seleccionada lleva un anillo ember.
- Modo edición (solo Owner y Manager): arrastrar, redimensionar y cambiar forma, con guardado en la API. Zoom y desplazamiento.
- Panel de detalle: nombre, estado, comensales, hora de llegada, camarero, líneas del pedido abierto y total. Acción principal según el estado: Abrir mesa, Ver pedido o Cobrar. Además, Añadir platos y Mover mesa (traslada el pedido a otra mesa libre). Mesa sin pedido: estado vacío explicativo.
- "Por limpiar" → botón "Marcar limpia", que la deja libre.
- Tiempo real por SignalR (TableStatusChanged, avisos y pedidos).
- Accesible con teclado: flechas para moverse entre mesas, Enter para seleccionar.

Hecho cuando: coincide con el mockup con el plano del tenant demo, los cambios hechos en otro terminal o desde la PWA se ven al momento y el modo edición guarda y recupera posiciones.
```

### P21 · Escritorio: Pedidos y cobro

```text
Rama: p21-avalonia-orders

Construye Pedidos siguiendo .plan/mockups/Orders.dc.html y porta el comportamiento de WinForms (Views/Orders/*, incluidos NewOrderDialog, OrderDetailDialog y PaymentDialog).

- Tablero de 4 columnas: Nuevos (Pending y Confirmed), En cocina (Preparing), Listos para servir (Ready), Servidos (Served). Cada columna con contador y estado vacío.
- Filtro por origen: Todos, QR, Sala.
- Tarjeta: mesa, origen, número de pedido, comensales, líneas, nota destacada si la hay, tiempo e importe. Borde rojo si va con retraso. Botón de acción según la columna (Enviar a cocina, Marcar listo, Marcar servido, Cobrar), que llama a UpdateOrderStatus respetando las transiciones del dominio.
- Detalle del pedido al pulsar la tarjeta: líneas editables mientras esté en Nuevos (añadir y quitar con los comandos existentes), historial de estados y cancelar con motivo (botón danger y confirmación).
- Nuevo pedido desde sala: elegir mesa, buscador de productos con categorías, cantidades y notas, y enviar.
- Cobro: total, desglose de IVA correcto, efectivo (con cambio), tarjeta (registro manual, sin TPV integrado en v1.0) o división a partes iguales o por platos, con propina opcional. Al cobrar, se cierra el aviso de cuenta, la mesa pasa a Por limpiar y se ofrece imprimir el ticket (P24).
- Arrastrar tarjetas entre columnas es opcional; los botones son el camino principal.

Hecho cuando: el ciclo completo de un pedido de la PWA y de uno creado en sala funciona en el tablero, y los importes cobrados cuadran con los de la base de datos.
```

### P22 · Escritorio: Cocina (KDS)

```text
Rama: p22-avalonia-kitchen

Construye la pantalla de cocina siguiendo .plan/mockups/Kitchen.dc.html y porta lo útil de WinForms (Views/Kitchen/*).

- A pantalla completa y sin barra lateral: logo, nombre de la partida, contadores (en cola, tiempo medio), reloj grande y "Salir".
- Partidas: configurables en Ajustes (Caliente, Fría, Postres…) con las categorías de producto que ve cada una. Un terminal de cocina muestra su partida; "Todas" por defecto.
- Tickets en rejilla adaptable, de más antiguo a más nuevo. Cabecera coloreada por tiempo de espera: menos de 10 min verde, de 10 a 18 amarillo y más de 18 rojo. Los umbrales son configurables.
- Líneas grandes (19 px o más) con la cantidad en ember y las notas y alergias en amarillo. Pulsar una línea la marca como hecha (tachada). Ese estado vive en el terminal, no en el backend.
- "Listo" de 56 px: pasa el pedido a Ready y avisa a sala y al cliente. Con todas las líneas marcadas cambia a "Listo · avisar a sala" en ember.
- "Recuperar último ticket": devuelve el último pedido marcado listo a Preparing durante los 2 minutos siguientes. Si el dominio no permite esa transición, añádela con su registro en el historial y su test.
- Sonido al llegar un pedido nuevo (NotificationSound de WinForms), con volumen en Ajustes.
- Atajos de teclado para teclados bump: números 1–9 para seleccionar ticket y Enter para listo.

Hecho cuando: un pedido enviado desde la PWA aparece en cocina en menos de 2 s con sonido, y al marcarlo listo el cliente lo ve en Seguimiento y el camarero en Pedidos.
```

### P23 · Escritorio: Carta

```text
Rama: p23-avalonia-menu

No hay mockup de esta pantalla: hazla con los mismos componentes y patrones que Pedidos y Mesas, y porta el comportamiento de WinForms (Views/Menu/MenuManagementControl y ProductEditDialog).

- Lista de categorías a la izquierda (reordenables, crear, renombrar y ocultar) y productos de la categoría en una tabla: foto pequeña, nombre, precio, tags, stock y un interruptor de disponible.
- Interruptor de disponible y stock editables en línea: es lo que se usa en pleno servicio. Al cambiarlo, la PWA se entera al momento (ProductAvailabilityChanged).
- Editor de producto en panel lateral: nombre, descripción, precio, categoría, tags, alérgenos (14 de la normativa europea), foto (subida al almacenamiento que use la API), opciones si existen (P11) y duplicar o eliminar con confirmación.
- Búsqueda por nombre y filtro "solo agotados".
- Solo Owner y Manager pueden editar; los demás roles no ven la sección.

Hecho cuando: crear, editar y agotar un producto se refleja en la carta de la PWA sin recargar, y los cambios sobreviven a reiniciar la API.
```

### P24 · Escritorio: offline, impresión y ajustes

```text
Rama: p24-avalonia-offline-print

Porta desde WinForms lo que hace usable la app en un restaurante real:

1. Cola offline (Data/LocalDatabase, SyncService y ConflictResolutionDialog de WinForms): sin conexión, crear pedidos y cambiar estados se guardan en SQLite y se envían al volver la red, en orden y sin duplicar. Si hay conflicto (el pedido cambió en otro terminal), un diálogo con las dos versiones permite elegir. El indicador de la barra lateral muestra "Sin conexión · N cambios pendientes".
2. Impresión de tickets ESC/POS (EscPosBuilder y RawPrinterHelper): ticket de cocina al enviar un pedido (opcional por partida) y ticket de cuenta al cobrar, con desglose de IVA correcto, datos fiscales del restaurante y número de ticket. En Windows, impresora del sistema; en Linux, CUPS o un dispositivo de red por IP:9100. Si no hay impresora, se ofrece el PDF (QuestPDF ya está en el backend).
3. Ajustes (Owner y Manager): datos del terminal (nombre, revocar emparejamiento), impresoras y prueba de impresión, partidas de cocina y umbrales de tiempo, sonido, caducidad del turno y versión de la app.
4. Tests: cola offline (orden, reintentos, duplicados, conflicto) y generador ESC/POS (bytes esperados de un ticket conocido).

Hecho cuando: desconectando la red, creo y sirvo un pedido, reconecto y todo queda sincronizado y consistente, y un ticket de prueba sale bien por una impresora térmica o, sin ella, en el PDF.
```

### P25 · Escritorio: instalador, adiós WinForms y CI

```text
Rama: p25-desktop-release

1. Velopack: instalador para Windows (Setup.exe) y paquete para Linux (AppImage), con actualizaciones automáticas desde GitHub Releases. El UpdateService existente se sustituye por el de Velopack; la app comprueba al arrancar y aplica la actualización al cerrar turno, nunca a mitad de servicio.
2. Icono y metadatos de la app con el logo de P07 (nombre, versión y publisher "Noah Lecegui").
3. Borra el proyecto WinForms RushOrder.Desktop y RushOrder.Desktop.Tests, y sus referencias en la solución y en CI. Antes, comprueba punto por punto que todo lo de la lista de features del README está portado o descartado a propósito, y dame esa tabla.
4. CI: compilar y pasar los tests del escritorio en windows-latest y ubuntu-latest. En las tags v*, generar los paquetes de Velopack y adjuntarlos a la GitHub Release como borrador.
5. README: la sección de escritorio pasa a hablar solo de Avalonia, con requisitos y cómo ejecutarla.

Hecho cuando: instalo la app en un Windows limpio con Setup.exe, arranca, se empareja con la demo y se actualiza sola al publicar una versión de prueba; ya no queda código WinForms en el repo.
```

---

## Fase 6 — Despliegue, demo y release

### P26 · Despliegue en el VPS

```text
Rama: p26-vps-deploy

Despliego en mi VPS de Contabo (Ubuntu, Docker). Dominio: [TU_DOMINIO]. Subdominios: app.[TU_DOMINIO] para la PWA y api.[TU_DOMINIO] para la API.

1. docker-compose.prod.yml revisado: PostgreSQL 16, Redis 7, API (.NET 10), PWA estática y Caddy delante con HTTPS automático (Let's Encrypt), HTTP/2 y cabeceras de seguridad (HSTS, CSP compatible con Stripe y SignalR, X-Content-Type-Options, Referrer-Policy). Healthchecks en todos los servicios y reinicio automático.
2. La API solo es accesible a través de Caddy. Postgres y Redis sin puertos publicados.
3. WebSockets de SignalR funcionando a través de Caddy, con el timeout adecuado.
4. Secretos en .env.production fuera del repo. Actualiza .env.production.example con todas las variables y su explicación.
5. Stripe en modo test: webhook a api.[TU_DOMINIO], con verificación de firma.
6. Copias de seguridad: el script backup-postgresql.sh existente, con cron diario en el host, rotación de 7 días y la prueba de restauración documentada en docs/runbooks/disaster-recovery.md.
7. docs/deployment.md: cómo levantarlo desde cero en un VPS nuevo, en pasos que yo pueda seguir.
8. No toques el Terraform de Azure: en el README queda como camino alternativo, no el principal.

No ejecutes nada contra el servidor: prepara los archivos y los comandos, y dime exactamente qué tengo que hacer yo en el VPS.

Hecho cuando: sigo docs/deployment.md en el VPS y https://app.[TU_DOMINIO] abre la PWA, https://api.[TU_DOMINIO]/health responde 200 y un pedido completo funciona.
```

### P27 · Entrega continua y demo pública

```text
Rama: p27-cd-demo

1. GitHub Actions: workflow de despliegue en cada tag v* (y manual con workflow_dispatch). Construye y publica las imágenes en GitHub Container Registry, entra por SSH en el VPS con una clave solo para despliegues, hace pull y docker compose up -d, aplica las migraciones y comprueba /health. Si el healthcheck falla, vuelve a la imagen anterior.
2. Elimina o adapta cd-staging.yml y cd-production.yml de Azure: no pueden quedar workflows que nunca se ejecutan. Si los conservas para la vía Azure, que estén desactivados y documentados.
3. Modo demo (variable DEMO_MODE=true):
   - Reinicio nocturno del tenant demo a las 04:00 (Europe/Madrid): borra pedidos, pagos y avisos, y vuelve a sembrar carta, mesas, personal, PINs y algunos pedidos de ejemplo con horas recientes, para que el Inicio no esté vacío.
   - Banner discreto en la PWA y en el escritorio: "Demo · los datos se reinician cada noche".
   - Pagos solo con Stripe en modo test.
   - QR imprimibles de 3 mesas de demo en una página pública (/demo) con instrucciones, para que cualquiera pueda probar desde el móvil.
   - El escritorio puede conectarse a la demo con un appsettings.Demo.json que trae un token de terminal válido solo para el tenant demo, revocable y que se regenera en cada reinicio.
4. Alerta si la demo se cae (healthcheck externo gratuito o un cron en el propio VPS que me avise por email).

Hecho cuando: al crear el tag v0.9.0-rc1 se despliega solo, la demo pública funciona desde el móvil con un QR de /demo y a la mañana siguiente los datos están reiniciados.
```

### P28 · Prueba de punta a punta

```text
Rama: p28-e2e-verification

Verificación final antes de publicar. No añadas funcionalidades: encuentra y corrige fallos.

1. Clona el repo desde cero en una carpeta temporal y sigue el README al pie de la letra (infraestructura, API, PWA y escritorio). Apunta cada paso que falle o que no esté explicado.
2. Recorrido completo contra la demo desplegada, con el escritorio en Windows y la PWA en un móvil o emulado:
   QR de la mesa 4 → pedido de 2 platos con nota → aparece en Inicio, Pedidos y Cocina → cocina lo marca listo → el cliente recibe el push → el camarero lo sirve → segunda ronda → el cliente pide la cuenta → aparece en Mesas como "Pide la cuenta" → el cliente paga a partes iguales entre 2 con tarjetas de prueba → la mesa queda por limpiar → el camarero la marca limpia.
3. Lo mismo con la red del escritorio cortada a mitad de servicio.
4. Seguridad básica: repasa docs/security/pentest-checklist.md contra el entorno real y marca lo que pasa y lo que no; un tenant no puede ver datos de otro (pruébalo con un segundo tenant); el token de sesión de mesa no sirve para otra mesa; rate limits activos.
5. Rendimiento: el escenario de k6 order-flow contra la demo con una carga razonable para un VPS pequeño. Apunta p95 y errores.
6. Corrige todo lo que encuentres, en commits separados por problema, y entrega un informe en .plan/verification.md con lo probado, lo corregido y lo pendiente.

Hecho cuando: el recorrido completo funciona dos veces seguidas sin intervención y el informe no tiene bloqueantes abiertos.
```

### P29 · README final y release v1.0.0

```text
Rama: p29-release

Prepara la publicación de la v1.0.0.

1. Reescribe README.md (en inglés, como el actual) con voz humana y en primera persona, sin frases de relleno ni fórmulas genéricas:
   - Qué es Rush Order en dos frases y para quién.
   - Enlace a la demo, a la página /demo con los QR y al vídeo (dejo un hueco [VIDEO_URL] que relleno yo).
   - Capturas reales: las 6 de la PWA de P15 y Login, Inicio, Mesas, Pedidos y Cocina del escritorio (hazlas con el tenant demo, ventana de 1440 × 900, en docs/screenshots/desktop-*.png).
   - Arquitectura: el diagrama actual actualizado (Avalonia en lugar de WinForms, Caddy y el VPS) y las decisiones con su porqué: Clean Architecture, CQRS, EF Core + Dapper, RLS, sesión de mesa firmada, login por PIN y tokens compartidos.
   - Stack actualizado (.NET 10, Avalonia 12, React 19).
   - Cómo ejecutarlo en local, tests y despliegue (enlace a docs/deployment.md).
   - Qué haría después: reservas, informes, recomendaciones con ML, integración con TPV.
   - Licencia.
   Todo lo que el README afirme tiene que ser verdad hoy: comprueba cada comando y cada cifra (número de tests, cobertura).
2. CHANGELOG.md con la v1.0.0 resumida por áreas.
3. Revisa que no quede ninguna referencia a WinForms, Rush Red, Poppins, master, .NET 8 ni a funciones fuera de alcance como si existieran.
4. Prepara el texto de la GitHub Release v1.0.0 y la descripción y topics del repositorio (About), y dámelos para pegarlos yo.

No crees el tag ni publiques nada: dime los comandos exactos.

Hecho cuando: el README describe exactamente lo que hay, todas las imágenes enlazadas existen y tengo el texto de la release y del About listos.
```

---

## Lo que no hace Claude Code

Esto te toca a ti, después de P29:

- [ ] Grabar el vídeo de 60–90 s: escaneas el QR con el móvil, el pedido entra en el escritorio, cocina lo marca listo, llega el aviso al móvil y pagas. Sin música estridente, con subtítulos. Súbelo y pon el enlace en el README.
- [ ] Imprimir los QR de demo y probarlos con un móvil que no sea el tuyo.
- [ ] Crear el tag `v1.0.0`, revisar el borrador de la release con los instaladores y publicarla.
- [ ] Rellenar el About del repo (descripción, web de la demo, topics) con el texto de P29.
- [ ] Fijar Rush Order en tu perfil de GitHub y añadirlo al CV y a LinkedIn con el enlace a la demo.
- [ ] Revisar que la demo sigue viva una semana después (que el reinicio nocturno y las copias funcionan).

---

## Si algo se tuerce

- **Un prompt se queda grande:** divídelo. Pide a Claude Code que haga solo la primera mitad y lanza la segunda en otra sesión, en la misma rama.
- **Claude Code inventa algo que no existe en el backend:** recházalo. Los prompts piden parar en ese caso; recuérdaselo y vuelve a lanzarlo.
- **Un cambio rompe algo de una fase anterior:** arréglalo en una rama `fix-...` aparte antes de seguir, para que cada squash merge quede limpio.
- **Te quedas sin tiempo:** la webapp va antes que el escritorio a propósito. Si el escritorio se alarga, puedes lanzar P26–P29 justo después de P15: en P26 y P27 sáltate las partes del escritorio y en P29 deja fuera sus capturas. Cuando termines la fase 5, vuelve a pasar P28 y P29.
