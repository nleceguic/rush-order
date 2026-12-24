# Despliegue en un servidor propio

Guía vigente del despliegue de producción, el que sirve la demo. Así despliego Rush Order desde cero
en un VPS con Docker: un único `docker-compose.prod.yml` con
Caddy delante, la API, la webapp, PostgreSQL y Redis. Los valores entre `<…>` son tuyos:

| Marcador | Qué es |
|---|---|
| `<dominio>` | Dominio base. La webapp queda en `app.<dominio>` y la API en `api.<dominio>` |
| `<ip-pública>` | IP pública del servidor |
| `<usuario>` | Usuario sin privilegios que opera la producción (en el grupo `docker`) |
| `<dir>` | Carpeta de producción, por ejemplo `/opt/rush-order` |
| `<backups>` | Carpeta de las copias de seguridad |
| `<versión>` | Etiqueta de las imágenes, por ejemplo `1.0.0` |

## Requisitos

- Linux con Docker Engine y el plugin Compose v2.24 o posterior.
- Puertos 80 y 443 (TCP, y UDP 443 para HTTP/3) libres y abiertos al exterior. Caddy es el único
  contenedor que publica puertos: Docker se salta cortafuegos como ufw, así que ningún otro
  servicio del stack publica nada.
- Unos 3 GiB de RAM libres para los límites del stack (ver más abajo) y 4 GiB más mientras se
  construyen las imágenes en el propio servidor.
- Registros DNS `A` de `app.<dominio>` y `api.<dominio>` apuntando a `<ip-pública>`. Let's
  Encrypt valida por HTTP-01 en el puerto 80, así que deben resolver antes del primer arranque.

## Estructura en el servidor

```
<dir>/
  app/              copia del repositorio en la etiqueta que se despliega
  bin/              deploy-gate.sh, healthwatch.sh y rush, copiados del repositorio
  logs/             salida del aviso de caídas
  .env.production   configuración y contraseñas (600)
  secrets/          claves JWT (700; ficheros 600)
  current-version   versión y commit que corren (lo escribe la puerta)
  previous-version  los de antes
<backups>/          copias de seguridad (700)
```

`.env.production` y `secrets/` viven fuera de `app/` para que actualizar el código nunca los toque.

## Configuración

Todo lo que depende del dominio sale de `RUSH_DOMAIN`:

| Dónde | Valor |
|---|---|
| Hosts de Caddy y certificados | `app.<dominio>`, `api.<dominio>` |
| CORS de la API | `https://app.<dominio>` |
| URL de la API en la webapp y CSP | `https://api.<dominio>/api`, `wss://api.<dominio>` |
| QR de las mesas | `https://app.<dominio>/menu/<código>` |
| Enlaces de los emails y vuelta desde Stripe | `https://app.<dominio>/…` |
| Remitente por defecto | `noreply@<dominio>` |

La webapp lee la URL de la API en tiempo de ejecución: el build deja una marca en una etiqueta
`<meta>` de `index.html` y el nginx del contenedor la sustituye al servirla, con `RUSH_DOMAIN`.
La misma imagen sirve para cualquier dominio, y cambiar de dominio es cambiar una variable y
reiniciar, sin reconstruir. Lo prefiero a una variable de build porque las imágenes se
publican en un registro y no deben llevar el dominio dentro.

Copio `.env.production.example` a `<dir>/.env.production` y lo relleno; cada variable está
explicada allí. Las obligatorias: `RUSH_DOMAIN`, `ACME_EMAIL`, `RUSH_VERSION`,
`RUSH_SECRETS_DIR`, `POSTGRES_PASSWORD`, `POSTGRES_APP_PASSWORD`, `REDIS_PASSWORD` y las tres de Stripe; con
`DEMO_MODE=true`, también `DEMO_TERMINAL_TOKEN` y `SEED_DEMO_STAFF_PASSWORD`.

## Seguridad HTTP

- Caddy pone HSTS (`max-age=31536000; includeSubDomains`) en los dos hosts y quita `Server`.
- La webapp (nginx) envía CSP, `X-Content-Type-Options`, `Referrer-Policy` y
  `Permissions-Policy`. La CSP permite lo que necesitan Stripe (`js.stripe.com`,
  `api.stripe.com`, sus frames y `hooks.stripe.com` para 3-D Secure, y Link) y SignalR
  (`https://` y `wss://` a `api.<dominio>`). El detalle está en
  `pwa/nginx/security-headers.inc.template`.
- La API envía sus propias cabeceras (CSP `default-src 'none'`, `nosniff`, etc.) y confía en
  `X-Forwarded-For`/`X-Forwarded-Proto` porque solo Caddy llega a ella; así los límites de
  peticiones cuentan por cliente y no por el proxy.

## Recursos

El servidor es compartido, así que cada contenedor tiene límite de memoria y CPU:

| Servicio | Memoria | CPU | Por qué |
|---|---|---|---|
| postgres | 1 GiB | 1.0 | `shared_buffers` 256 MB y el resto para caché y conexiones |
| redis | 256 MiB | 0.5 | `maxmemory 200mb`; los datos son unos pocos MB |
| api | 1 GiB | 1.5 | .NET ajusta el heap al límite del contenedor (75 %) |
| pwa | 128 MiB | 0.5 | nginx sirviendo estáticos |
| caddy | 128 MiB | 0.5 | TLS y proxy para un tráfico pequeño |

En total, 2,5 GiB y 4 CPU como máximo, aunque en reposo usa bastante menos. Si un servicio
llega al límite de memoria, Docker lo reinicia y el resto del servidor no lo nota.

## Primer despliegue

Como root, una vez:

```bash
adduser --disabled-password --gecos "" <usuario>
usermod -aG docker <usuario>
install -d -o <usuario> -g <usuario> -m 750 <dir>
install -d -o <usuario> -g <usuario> -m 700 <backups>
```

Como `<usuario>`:

```bash
cd <dir>
git clone https://github.com/<propietario>/rush-order.git app
cd app && git checkout <etiqueta>

# Claves JWT propias de producción; nunca las de desarrollo
scripts/rotate-secrets.sh <dir>/secrets

cp .env.production.example <dir>/.env.production
chmod 600 <dir>/.env.production
# editar <dir>/.env.production

alias rush='docker compose -f <dir>/app/docker-compose.prod.yml --env-file <dir>/.env.production'
rush config --quiet          # valida el fichero y las variables
rush build                   # construye <prefijo>-api:<versión> y <prefijo>-web:<versión>
rush up -d
rush ps                      # todos "healthy"; api-keys "exited (0)"
```

El primer arranque de la API aplica las migraciones y crea los planes y el administrador de la
plataforma con una contraseña aleatoria. Con `SEED_DEMO_TENANT=true` siembra además el
restaurante de demostración, con sus cuatro usuarios y la contraseña de
`SEED_DEMO_STAFF_PASSWORD`.

Comprobaciones:

```bash
curl -fsS https://api.<dominio>/health        # 200 y "Healthy", sin más detalle
rush exec api curl -s http://127.0.0.1:8080/health   # cada comprobación, con tiempos y disco
curl -sI https://app.<dominio> | grep -i -e strict-transport -e content-security
```

Y desde el móvil: `https://app.<dominio>` abre la mesa de demostración.

## Stripe

En el panel de Stripe (modo test), *Developers → Webhooks → Add endpoint*:

- URL: `https://api.<dominio>/api/v1/payments/webhook`
- Versión de la API: `2024-09-30.acacia`, la que usa Stripe.net.
- Eventos: `payment_intent.succeeded`, `payment_intent.payment_failed` y
  `charge.dispute.created`; si se usan las suscripciones, también `invoice.payment_succeeded`,
  `invoice.payment_failed` y `customer.subscription.deleted`.

El secreto de firma (`whsec_…`) va en `STRIPE_WEBHOOK_SECRET`; la API rechaza con 400 cualquier
llamada cuya firma no valide. Tras cambiarlo: `rush up -d api`.

## Correo

Sin `SMTP_HOST` la web y los pedidos funcionan igual, pero no sale ningún email: ni el de
restablecer la contraseña, ni los recibos, ni las confirmaciones de reserva. Sirve cualquier proveedor con SMTP;
varios tienen un plan gratuito con un límite diario que sobra para un restaurante. Los pasos son
los mismos en todos:

1. Doy de alta en el proveedor el dominio que envía y creo en el DNS los registros que pide (SPF,
   DKIM y, si lo ofrece, DMARC). Sin ellos los emails acaban en spam. Un subdominio gratuito como
   los de DuckDNS no suele permitir esos registros: entonces verifico una única dirección como
   remitente, si el proveedor lo admite.
2. Creo unas credenciales SMTP. Casi siempre son distintas de las de entrar en el panel, y a veces
   el usuario es una palabra fija o la clave es un token.
3. Relleno `.env.production` con lo que indica el proveedor:

   ```bash
   SMTP_HOST=smtp.proveedor.example
   SMTP_SECURITY=starttls
   SMTP_PORT=587
   SMTP_USERNAME=<usuario SMTP>
   SMTP_PASSWORD=<clave SMTP>
   SMTP_FROM_ADDRESS=noreply@<dominio verificado>
   ```

   Los emails de bienvenida y de cuenta suspendida piden escribir a `SUPPORT_EMAIL`, que por defecto
   es `soporte@<RUSH_DOMAIN>`: ese buzón tiene que existir, o pongo otra dirección.

4. Reinicio la API con `<dir>/bin/rush up -d api`.

| `SMTP_SECURITY` | Puerto habitual | Cuándo |
|---|---|---|
| `starttls` (por defecto) | 587 | Lo normal. Pasa a TLS antes de identificarse; si el servidor no lo ofrece, no se envía nada |
| `tls` | 465 | El proveedor pide TLS directo, o la red bloquea el 587 |
| `none` | 25 o 1025 | Solo un servidor de la misma red privada, como MailHog en desarrollo |

Con otro valor la API no arranca. `SMTP_SECURITY` sustituye a `SMTP_USE_SSL`, que ya no se lee: quien
usara el puerto 465 tiene que poner `SMTP_SECURITY=tls`.

Para probarlo pido un restablecimiento de una cuenta cuyo buzón sea mío:

```bash
curl -i -X POST https://api.<dominio>/api/v1/auth/forgot-password \
  -H 'Content-Type: application/json' -d '{"email":"<email de la cuenta>"}'
```

La respuesta es la misma exista o no la cuenta, y también si el envío falla: el motivo queda en el
log (`<dir>/bin/rush logs api | grep "password reset email"`).

La cuenta de administración de la plataforma se crea con una contraseña aleatoria, y se entra en ella
pidiendo un restablecimiento a su dirección, `SEED_ADMIN_EMAIL` (por defecto `admin@<dominio>`). Antes
de configurar un SMTP compruebo que esa dirección es mía: quien lea ese buzón es el administrador de
todos los restaurantes. Si la cambio, al reiniciar la API la cuenta pasa a la dirección nueva.

## Despliegue automático

Cada etiqueta `v*` (por ejemplo `v0.9.0-rc1`) dispara `.github/workflows/deploy.yml`, que:

1. Construye y publica en GHCR `ghcr.io/<propietario>/rush-order-api:<versión>` y
   `ghcr.io/<propietario>/rush-order-web:<versión>`.
2. Entra al servidor por SSH como `<usuario>` y pide `deploy v<versión>`.

La misma etiqueta dispara `desktop-release.yml`, que deja los instaladores en un borrador de
release. Los dos flujos no comparten nada: uno solo publica imágenes y despliega, el otro solo
crea el borrador, y cada uno tiene su grupo de concurrencia.

Desde *Actions → Deploy → Run workflow* se puede desplegar otra vez una etiqueta o pedir
`rollback`, que vuelve a la versión que corría antes de la actual.

### La puerta del servidor

La clave del workflow solo puede ejecutar `infrastructure/deploy/deploy-gate.sh`: lo fuerza
`authorized_keys` con `restrict`: sin reenvío de ningún tipo, sin terminal y sin `~/.ssh/rc`, y
lo mismo con cualquier opción que traiga una versión futura de OpenSSH. El script acepta exactamente
`deploy vX.Y.Z` (con sufijo opcional, `-rc1`) o `rollback` y rechaza cualquier otra cosa antes de
tocar nada. Al desplegar:

1. Trae la etiqueta al checkout de `<dir>/app`.
2. Hace una copia de seguridad (`scripts/backup-postgresql.sh`): una versión nueva puede migrar
   la base de datos, y volver al código anterior no deshace una migración.
3. Cambia el checkout a la etiqueta, descarga las imágenes y arranca con `up -d --wait`.
4. Comprueba `https://api.<dominio>/health` y `https://app.<dominio>/healthz` a través de Caddy.
5. Si algo falla, enseña el estado y los logs de la API, y vuelve a arrancar la versión anterior.

Lo que corre queda en `<dir>/current-version` (`<versión> <commit>`), y lo anterior en
`<dir>/previous-version`. Para manejar el stack a mano uso `<dir>/bin/rush`, que pasa a Compose
la versión de `current-version`; desde el primer despliegue por la puerta, el alias `rush` del
resto de esta guía es `alias rush='<dir>/bin/rush'`:

```bash
<dir>/bin/rush ps
<dir>/bin/rush logs -f api
```

La puerta se instala a mano y no se ejecuta desde el checkout, para que una etiqueta no pueda
cambiar la puerta por la que pasa. Cuando cambie en el repositorio, la reinstalo (como `<usuario>`):

```bash
install -m 755 <dir>/app/infrastructure/deploy/deploy-gate.sh <dir>/bin/deploy-gate.sh
```

### Preparación (una vez)

Como `<usuario>`, en el servidor:

```bash
install -d -m 750 <dir>/bin <dir>/logs
install -m 755 <dir>/app/infrastructure/deploy/deploy-gate.sh <dir>/app/infrastructure/deploy/healthwatch.sh \
  <dir>/app/infrastructure/deploy/rush <dir>/bin/
```

En mi máquina, una clave solo para esto, sin frase de paso porque la usa un robot:

```bash
ssh-keygen -t ed25519 -N "" -C "rush-order deploy" -f ./rush-deploy
```

En el servidor, como `<usuario>`, la clave pública con sus restricciones en una sola línea:

```bash
printf 'command="<dir>/bin/deploy-gate.sh",restrict %s\n' \
  "$(cat rush-deploy.pub)" >> ~/.ssh/authorized_keys
chmod 600 ~/.ssh/authorized_keys
```

La clave del servidor, leída por la IP pública y comprobada contra la huella que da el propio
servidor (`ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub`):

```bash
ssh-keyscan -t ed25519 <ip-pública> > known_hosts
ssh-keygen -lf known_hosts
```

Los secretos del repositorio, con `gh`:

```bash
gh secret set DEPLOY_SSH_KEY < rush-deploy
gh secret set DEPLOY_HOST --body "<ip-pública>"
gh secret set DEPLOY_KNOWN_HOSTS < known_hosts
shred -u rush-deploy
```

Y una prueba de que la puerta rechaza lo demás:

```bash
ssh -i rush-deploy -o IdentitiesOnly=yes <usuario>@<ip-pública> id   # "refused", código 2
```

### Imágenes de GHCR

Un paquete nuevo de GHCR en una cuenta personal nace **privado**, aunque el repositorio sea
público. Lo más simple es hacer públicos los dos paquetes tras el primer despliegue:
*GitHub → Packages → rush-order-api → Package settings → Change visibility → Public*, y lo mismo
con `rush-order-web`. Las imágenes no llevan secretos ni el dominio. Así el servidor no necesita
credenciales.

Si prefiero que sigan privados, el servidor necesita un token de solo lectura: un *personal access
token (classic)* con únicamente el permiso `read:packages` (los tokens de grano fino no sirven
para GHCR). Como `<usuario>`:

```bash
docker login ghcr.io -u <propietario> --password-stdin    # pegar el token y Ctrl-D
```

Queda en `~/.docker/config.json` de `<usuario>` (600). Caduca cuando lo diga el token; al
renovarlo, se repite el `docker login`.

### De un despliegue construido en el servidor a GHCR

Si lo que corre se construyó en el servidor (`rush-order-api:<versión>`), en `.env.production`
pongo `RUSH_IMAGE_PREFIX=ghcr.io/<propietario>/rush-order` y dejo `RUSH_VERSION` con la versión
que corre: la puerta la lee la primera vez para saber a qué volver. Para que esa vuelta funcione
sin registro, retiqueto las imágenes locales:

```bash
docker tag rush-order-api:<versión> ghcr.io/<propietario>/rush-order-api:<versión>
docker tag rush-order-web:<versión> ghcr.io/<propietario>/rush-order-web:<versión>
```

### Migraciones y vuelta atrás

Las migraciones se aplican al arrancar la API. Si una versión nueva migra y luego falla, la
anterior arranca sobre el esquema nuevo; funciona mientras las migraciones solo añadan. Si no,
restauro la copia que la puerta hizo antes de desplegar (`docs/runbooks/disaster-recovery.md`).

### Row-Level Security: la API como `rushorder_app`

PostgreSQL no aplica Row-Level Security al dueño de las tablas, y `POSTGRES_USER` lo es (en la
imagen oficial, además, es superusuario). Por eso la API usa dos conexiones:

- `POSTGRES_USER` solo al arrancar: aplica las migraciones, siembra y, en modo demo, reinicia el
  restaurante de demostración. También lo usa el panel de administración de la plataforma, que lee
  todos los tenants a propósito.
- `rushorder_app` para todo lo demás: cada petición y cada trabajo en segundo plano fija su tenant
  antes de cada consulta, y las políticas `tenant_isolation` ocultan las filas de los demás aunque
  una consulta se salte los filtros de EF Core. Lo que llega sin tenant (iniciar sesión, el webhook
  de Stripe, un cliente que se registra) lo averigua con funciones `resolve_tenant_by_*`, que solo
  devuelven el tenant de una fila.

La contraseña de `rushorder_app` está en `POSTGRES_APP_PASSWORD`; la API se la pone al rol al
arrancar, así que cambiarla es editar `.env.production` y reiniciar.

**Pasar un servidor ya desplegado**, sin tocar los datos:

1. Genero la contraseña y la añado a `<dir>/.env.production`:

   ```bash
   echo "POSTGRES_APP_PASSWORD=$(openssl rand -base64 32 | tr -d '/+=' | cut -c1-32)" >> <dir>/.env.production
   ```

2. Despliego la versión que lo trae, como cualquier otra (un tag `v*`). La puerta hace la copia de
   seguridad; al arrancar, la API aplica la migración `GrantAppRoleLogin` (devuelve el LOGIN al rol,
   que ya tenía sus permisos y políticas, y crea las funciones de resolución), pone la contraseña y
   empieza a atender como `rushorder_app`. No se mueve ni se reescribe ninguna fila.

3. Compruebo que las conexiones de la API son del rol nuevo y que todo responde:

   ```bash
   <dir>/bin/rush exec postgres sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" \
     -c "SELECT usename, count(*) FROM pg_stat_activity WHERE datname = current_database() GROUP BY usename;"'
   curl -fsS https://api.<dominio>/health
   ```

   Después pruebo a mano un inicio de sesión del personal, un pedido desde un QR y, en la demo, un
   pago de prueba.

4. Si algo falla, la vuelta atrás de la puerta (`rollback`) arranca la versión anterior, que se
   conecta como `POSTGRES_USER`: la migración solo añade, así que no hace falta restaurar nada.

## Modo demo

Con `DEMO_MODE=true` en `.env.production` el despliegue es la demo pública:

- Cada noche a las 04:00 (hora de Madrid), un servicio de la API borra pedidos, pagos, avisos,
  reservas y clientes del restaurante de demostración y vuelve a sembrar carta, mesas, personal
  con PIN 1234 y unos pedidos de ejemplo. Si la API estaba parada a esa hora, lo hace al arrancar.
  El tenant, el restaurante y el terminal de la demo conservan sus identificadores, y las mesas 1,
  10 y 13 sus códigos QR, para que los instaladores y los QR impresos sigan funcionando.
- Cada hora a y media, otro servicio da por servidos y pagados los pedidos abiertos de más de una
  hora, libera las mesas que se quedan sin nada abierto y crea dos o tres pedidos de hace unos
  minutos (uno nuevo, uno en cocina y, a veces, uno listo), sin pasar nunca de ocho pedidos
  activos. Así la demo no amanece con pedidos de ocho horas de retraso a media tarde.
- La webapp y el escritorio muestran "Demo · los datos se reinician cada noche".
- La API no arranca si las claves de Stripe no son de test (`sk_test_`/`rk_test_` y `pk_test_`).
- `https://app.<dominio>/demo` enseña los QR de las tres mesas e instrucciones para el móvil.
- El aviso de "tu pedido está listo" necesita `VAPID_SUBJECT`, `VAPID_PUBLIC_KEY` y
  `VAPID_PRIVATE_KEY`. Sin ellas `GET /api/v1/web-push/public-key` responde 404 y ningún móvil
  recibe el aviso. Las genero una vez en el servidor, las pongo en `.env.production` y reinicio la
  API; la webapp lee la clave pública de la API, así que no hace falta volver a desplegar:

  ```bash
  docker run --rm node:24-alpine npx -y web-push generate-vapid-keys
  <dir>/bin/rush up -d api
  ```
- El personal y las mesas del tenant demo tienen límites más estrictos: 120 peticiones por minuto
  por persona y dirección IP (todos los visitantes entran con el mismo personal), 60 por mesa
  (300 en el resto) y 5 pedidos por mesa cada 15 minutos (10 en el resto).
- Nadie atiende la demo: si un visitante paga en una mesa, el pedido del siguiente la deja limpia
  en lugar de rechazarse hasta el reinicio. Fuera de la demo, una mesa por limpiar sigue sin
  aceptar pedidos.
- Cualquiera con un instalador entra como propietario, así que en la demo no se revocan terminales
  (el token del terminal demo se cambia desde la configuración, ver abajo) ni se suben fotos, que
  sobrevivirían al reinicio y llenarían el disco.
- El personal de la demo no puede pedir un email para restablecer la contraseña: sus direcciones son
  inventadas, en un dominio que no es mío. Tampoco se puede contratar ni cancelar una suscripción
  (la API responde 403), ni salen los emails de pago pendiente y cuenta suspendida.
- El tenant demo no caduca (su prueba de 30 días pasa a cuenta activa) y su cocina no cierra: la
  webapp no deja pedir fuera del horario de cocina, y la demo se prueba a cualquier hora.

### El terminal de la demo

`DEMO_TERMINAL_TOKEN` (al menos 32 caracteres) es el token del terminal "Terminal demo". La API
guarda solo su hash y el reinicio nocturno no lo cambia. Lo genero una vez:

```bash
openssl rand -base64 48 | tr -d '/+=' | cut -c1-48
```

y pongo el mismo valor en `.env.production` y en GitHub, junto con el dominio que usan los
instaladores:

```bash
gh secret set DEMO_TERMINAL_TOKEN --body "<token>"
gh variable set RUSH_DOMAIN --body "<dominio>"
```

`desktop-release.yml` escribe con ellos un `appsettings.Demo.json` junto al ejecutable, y la app
se conecta sola a la demo como ese terminal. El token viaja dentro de los instaladores, que son
públicos: da acceso al restaurante de demostración y a nada más. Para revocarlo cambio
`DEMO_TERMINAL_TOKEN` en el servidor y en GitHub, reinicio la API (`<dir>/bin/rush up -d api`) y
publico una release nueva: los instaladores anteriores dejan de conectarse.

## Aviso de caídas

`healthwatch.sh` comprueba `https://api.<dominio>/health` y, tras dos fallos seguidos, escribe por
Telegram; un solo aviso por caída y otro cuando vuelve. Lee `TELEGRAM_BOT_TOKEN` y
`TELEGRAM_CHAT_ID` de `.env.production`. Lo programo en el cron de `<usuario>`:

```bash
(crontab -l 2>/dev/null; echo '*/5 * * * * <dir>/bin/healthwatch.sh >> <dir>/logs/healthwatch.log 2>&1') | crontab -
```

Para probarlo sin tirar nada, apunto `RUSH_DOMAIN` de una copia del fichero a un nombre que no
existe y lo ejecuto dos veces con `RUSH_ENV_FILE=<copia> RUSH_HEALTHWATCH_STATE=/tmp/hw.state`.

## Instancia de pruebas

Para que alguien pruebe la app con un restaurante suyo, sin la demo, levanto en el mismo servidor
un segundo stack con su propia base de datos: `app.staging.<dominio>` y `api.staging.<dominio>`.
El Caddy de producción tiene los puertos 80 y 443, así que saca los certificados de esos dos
nombres y los reenvía a una pasarela del stack de pruebas
(`infrastructure/staging/docker-compose.staging.yml`). Solo la pasarela entra en la red de
producción, con el nombre `staging-gateway`; la API de pruebas no, porque allí respondería
también a `api` y producción le mandaría peticiones.

Lo instalo en una carpeta propia, con un checkout de la misma etiqueta que producción:

```bash
mkdir -p <staging> && cd <staging>
git clone https://github.com/<propietario>/rush-order.git app
cd app && git checkout <etiqueta>
scripts/rotate-secrets.sh <staging>/secrets
cp .env.production.example <staging>/.env && chmod 600 <staging>/.env
```

En `<staging>/.env` cambian respecto a producción: `RUSH_DOMAIN=staging.<dominio>`, contraseñas
nuevas de PostgreSQL y Redis, `RUSH_SECRETS_DIR=<staging>/secrets`, `SEED_DEMO_TENANT=false` y
`DEMO_MODE=false`. Sin el modo demo las claves de Stripe pueden ser de test; para cobrar con
tarjeta hace falta además un webhook propio apuntando a `https://api.staging.<dominio>`.

```bash
alias staging='docker compose -f <staging>/app/docker-compose.prod.yml -f <staging>/app/infrastructure/staging/docker-compose.staging.yml --env-file <staging>/.env'
staging pull --quiet api api-keys pwa
staging up -d --no-build --wait
curl -fsS https://api.staging.<dominio>/health
```

El primer arranque crea solo los planes y el administrador de la plataforma. Para dar de alta un
restaurante llamo a `POST https://api.staging.<dominio>/api/v1/onboarding/register`, que le crea
cinco mesas y unos platos de ejemplo; si tiene que empezar vacío, los borro con la cuenta del
propietario desde la app de escritorio o la API.

La app de escritorio publicada entra sola en la demo. Para la instancia de pruebas uso la versión
portable, sin `appsettings.Demo.json` y con `ApiBaseUrl` apuntando a `https://api.staging.<dominio>`
y `Updates:Source` vacío en su `appsettings.json`, para que una actualización no la devuelva a la
demo. Se empareja como un terminal nuevo, con el email y la contraseña del propietario.

`staging down` la para; con `-v` borra también sus datos. Producción no se entera: mientras no
corre, los dos nombres responden 502.

## Otros sitios en el mismo Caddy

El Caddy de producción es la única entrada del servidor, así que otros servicios que quiera
publicar pasan también por él. No los añado al `Caddyfile` del checkout: la puerta no puede
cambiar de versión sobre un fichero modificado a mano y el despliegue se para. Cada sitio va en
un fichero `*.caddy` de una carpeta fuera de `app/`, que nombro en `RUSH_CADDY_SITES_DIR`:

```bash
install -d -m 750 <dir>/caddy-sites
cat > <dir>/caddy-sites/status.caddy <<'CADDY'
status.{$RUSH_DOMAIN} {
	import common
	reverse_proxy <contenedor>:<puerto>
}
CADDY
```

El contenedor tiene que estar en la red `rush-prod_edge`. Caddy lee la carpeta al arrancar: tras
añadir o cambiar un sitio, `rush exec caddy caddy reload --config /etc/caddy/Caddyfile`.

## Parar y retirar

```bash
rush stop                    # para los contenedores; se arrancan con rush start
rush down                    # los borra; los volúmenes (datos, certificados) se quedan
```

Solo afectan al proyecto `rush-prod`. `rush down -v` borra también los volúmenes, con la base de
datos y los certificados: solo para retirar la instalación del todo y después de una copia.

## Copias de seguridad

`scripts/backup-postgresql.sh` vuelca la base de datos y las fotos de los platos en `<backups>`, y
`scripts/restore-test-postgresql.sh` comprueba que una copia se restaura. La programación, la
rotación y la restauración están en `docs/runbooks/disaster-recovery.md`.

## Rotar las claves JWT

```bash
scripts/rotate-secrets.sh <dir>/secrets
rush up -d --force-recreate api-keys api
```

Las sesiones del personal se cierran y las mesas piden escanear el QR de nuevo. El par anterior
queda junto al nuevo con la fecha en el nombre, por si hay que volver atrás.
