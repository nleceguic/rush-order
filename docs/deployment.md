# Despliegue en un servidor propio

Así despliego Rush Order desde cero en un VPS con Docker: un único `docker-compose.prod.yml` con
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
  .env.production   configuración y contraseñas (600)
  secrets/          claves JWT (700; ficheros 600)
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
| Enlaces de los emails | `https://app.<dominio>/…` |
| Remitente por defecto | `noreply@<dominio>` |

La webapp lee la URL de la API en tiempo de ejecución: el build deja una marca en una etiqueta
`<meta>` de `index.html` y el nginx del contenedor la sustituye al servirla, con `RUSH_DOMAIN`.
La misma imagen sirve para cualquier dominio, y cambiar de dominio es cambiar una variable y
reiniciar, sin reconstruir. Lo prefiero a una variable de build porque las imágenes se van a
publicar en un registro y no deben llevar el dominio dentro.

Copio `.env.production.example` a `<dir>/.env.production` y lo relleno; cada variable está
explicada allí. Las obligatorias: `RUSH_DOMAIN`, `ACME_EMAIL`, `RUSH_VERSION`,
`RUSH_SECRETS_DIR`, `POSTGRES_PASSWORD`, `REDIS_PASSWORD` y las tres de Stripe.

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
curl -fsS https://api.<dominio>/health        # 200 y "Healthy"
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

## Actualizar

```bash
cd <dir>/app && git fetch --tags && git checkout <etiqueta nueva>
# subir RUSH_VERSION en <dir>/.env.production
rush build && rush up -d
```

Las migraciones nuevas se aplican al arrancar la API. Para volver atrás, la etiqueta y la
`RUSH_VERSION` anteriores; si la versión nueva migró la base de datos, restaurar la copia de antes
(ver `docs/runbooks/disaster-recovery.md`).

Con las imágenes publicadas en un registro, en lugar de `build`: `RUSH_IMAGE_PREFIX=ghcr.io/<propietario>/rush-order`
en `.env.production` y `rush pull && rush up -d`.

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
