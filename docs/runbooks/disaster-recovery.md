# Recuperación ante desastres

Procedimiento vigente de copias, restauración y respuesta a incidentes. Producción corre en un único servidor con Docker Compose, proyecto `rush-prod`
(ver [`docs/deployment.md`](../deployment.md)). Los marcadores son los de esa guía: `<dir>`,
`<backups>`, `<usuario>`, `<dominio>`.

| Objetivo | Valor | Por qué |
|---|---|---|
| RPO | 24 h | Una copia diaria |
| RTO | 1 h | Restaurar la última copia en el mismo servidor o en uno nuevo |

Todo se hace como `<usuario>` salvo lo marcado como root. En los ejemplos:

```bash
# docker compose del stack, con la versión que la puerta de despliegue dejó en <dir>/current-version
alias rush='<dir>/bin/rush'
```

## Qué se copia y dónde

`scripts/backup-postgresql.sh` escribe una carpeta por copia en `<backups>`:

| Fichero | Contenido |
|---|---|
| `postgres.dump` | `pg_dump -Fc` de la base de datos |
| `media.tar.gz` | El volumen `rush-prod_api_media`: las fotos de los platos, que solo existen ahí |
| `SHA256SUMS` | Sumas de los dos anteriores |

Antes de dar la copia por buena comprueba que `pg_restore` puede leer el volcado. Guarda las 7
más recientes y borra las anteriores, así que un día sin copia no se lleva ninguna buena por
delante. Los ficheros son legibles solo por `<usuario>`.

No se copian en `<backups>`:

- `<dir>/.env.production` y `<dir>/secrets/`: contienen secretos. Guárdalos aparte (gestor de
  contraseñas o copia cifrada). Sin las claves JWT basta con generar otras: solo cierra sesiones.
- Los certificados de Caddy: se vuelven a pedir solos.
- Las claves de Data Protection de la API (volumen `rush-prod_api_dataprotection`): sobreviven a
  recrear el contenedor; si se pierden, la API crea otras al arrancar.
- Redis: caché, tokens revocados y bloqueos de PIN que caducan solos.

Las copias están en el mismo disco que producción. Protegen de errores, borrados y corrupción, no
de perder el servidor: para eso hay que llevarlas a otra máquina ([pendiente](https://github.com/nleceguic/rush-order/issues/141)).

## Programación

Como root, una vez:

```bash
cat > /etc/cron.d/rush-order-backup <<'EOF'
# Copia diaria de Rush Order a las 03:30 (hora del servidor)
SHELL=/bin/bash
PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin
30 3 * * * <usuario> BACKUP_DIR=<backups> <dir>/app/scripts/backup-postgresql.sh >> <backups>/backup.log 2>&1
EOF
chmod 644 /etc/cron.d/rush-order-backup
```

cron lee `/etc/cron.d` solo; no hace falta reiniciarlo. Una copia a mano, como `<usuario>`:

```bash
BACKUP_DIR=<backups> <dir>/app/scripts/backup-postgresql.sh
```

Para saber si la de anoche se hizo: `tail <backups>/backup.log` y `ls -l <backups>`.

## Prueba de restauración

Una vez al mes, y siempre tras cambiar el script o la versión de PostgreSQL:

```bash
BACKUP_DIR=<backups> <dir>/app/scripts/restore-test-postgresql.sh
```

Comprueba las sumas, restaura el volcado más reciente en un contenedor `postgres:16-alpine`
temporal sin red y cuenta migraciones, tenants y pedidos. Borra el contenedor al acabar, pase o
falle. Producción no se toca.

## Escenario 1: la API no responde

```bash
rush ps                       # estado y healthchecks
rush logs --tail 200 api
curl -fsS https://api.<dominio>/health               # solo el estado general
rush exec api curl -s http://127.0.0.1:8080/health   # el detalle, solo desde el contenedor
```

- `unhealthy` con `postgres` o `redis` en error en el detalle: ver escenario 2.
- La API se reinicia en bucle tras una actualización: la puerta ya vuelve sola a la versión
  anterior si la nueva no responde al desplegar. Si el problema aparece después, *Actions → Deploy
  → Run workflow → rollback*, o en el servidor `SSH_ORIGINAL_COMMAND=rollback <dir>/bin/deploy-gate.sh`.
  Si la nueva versión aplicó migraciones, restaurar la copia que la puerta hizo justo antes de
  desplegar (escenario 3).
- Sin memoria (`OOMKilled` en `docker inspect`): revisar el límite en `docker-compose.prod.yml`.

`rush restart api` reinicia solo la API; nada de esto afecta a otros proyectos del servidor.

## Escenario 2: la base de datos no arranca o no acepta conexiones

```bash
rush logs --tail 200 postgres
docker system df -v | grep rush-prod     # espacio de los volúmenes
df -h /var/lib/docker
```

Disco lleno: liberar espacio (copias antiguas fuera del servidor, imágenes viejas de Rush Order
con `docker image rm`) y `rush up -d postgres`. Si los datos están corruptos, escenario 3.

## Escenario 3: restaurar una copia

Pierde lo escrito desde la copia. Con la webapp y la API paradas para que nadie escriba:

```bash
rush stop caddy api pwa
backup=<backups>/<carpeta>
(cd "$backup" && sha256sum --check SHA256SUMS)

# Base de datos: se borra y se recrea vacía, y se restaura el volcado
rush exec -T postgres sh -c 'dropdb -U "$POSTGRES_USER" --force "$POSTGRES_DB" && createdb -U "$POSTGRES_USER" "$POSTGRES_DB"'
rush exec -T postgres sh -c 'pg_restore -U "$POSTGRES_USER" -d "$POSTGRES_DB" --no-owner --exit-on-error' < "$backup/postgres.dump"

# Fotos
docker run --rm --network none -v rush-prod_api_media:/media -v "$backup":/backup:ro postgres:16-alpine \
  sh -c 'find /media -mindepth 1 -delete && tar -xzf /backup/media.tar.gz -C /media && chown -R 1654:1654 /media'

rush up -d
curl -fsS https://api.<dominio>/health
```

`1654` es el usuario `app` de la imagen de la API. Al arrancar, la API aplica las migraciones que
falten si la copia es de una versión anterior.

### En un servidor nuevo

Seguir [`docs/deployment.md`](../deployment.md) hasta `rush build` sin hacer `up`, copiar
`.env.production`, `secrets/` y la carpeta de la copia, y luego:

```bash
rush up -d postgres
# esperar a que esté healthy (rush ps) y seguir con la restauración de arriba
```

Apuntar los registros DNS de `app.<dominio>` y `api.<dominio>` a la IP nueva; Caddy pide los
certificados al arrancar.

## Escenario 4: un secreto comprometido

**Claves JWT** (cualquiera con la clave privada puede firmar tokens de cualquier usuario):

```bash
<dir>/app/scripts/rotate-secrets.sh <dir>/secrets
rush up -d --force-recreate api-keys api
```

Todo token firmado con la clave anterior deja de validar: el personal vuelve a iniciar sesión y
las mesas vuelven a escanear el QR. Para revocar también los refresh tokens:

```bash
rush exec -T postgres sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c '"'"'UPDATE refresh_tokens SET "IsRevoked" = true, "UpdatedAt" = now() WHERE "IsRevoked" = false;'"'"''
```

**Claves de Stripe:** revocarlas en el panel de Stripe, poner las nuevas en
`<dir>/.env.production` y `rush up -d api`. Si es el secreto del webhook, generar uno nuevo en el
endpoint del panel.

**Contraseñas de PostgreSQL o Redis:** solo se usan dentro de la red de Docker. Cambiarlas en
`.env.production`; para PostgreSQL además
`rush exec postgres psql -U <usuario de la base de datos> -c "ALTER ROLE <usuario de la base de datos> PASSWORD '<nueva>'"`
antes de `rush up -d`.

Comprobación: un token emitido antes de la rotación recibe 401, un inicio de sesión nuevo funciona
y, si se cambió Stripe, un pago de prueba llega a «Pago completado».

## Después de cualquier recuperación

- [ ] `https://api.<dominio>/health` responde 200 con `"Healthy"`
- [ ] `https://app.<dominio>` abre el menú desde el móvil
- [ ] El personal inicia sesión en la app de escritorio
- [ ] Un pedido llega a cocina y el seguimiento se actualiza solo en el móvil (SignalR)
- [ ] Un pago de prueba de Stripe se completa
- [ ] `rush logs --since 10m api` sin errores
- [ ] La copia de la noche siguiente aparece en `<backups>`
