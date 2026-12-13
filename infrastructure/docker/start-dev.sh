#!/usr/bin/env bash
# Starts what the API needs on a development machine: PostgreSQL, Redis, pgAdmin and MailHog.
# The API itself runs with `dotnet run`; the compose file's `api` service is there for whoever
# prefers it in a container (`docker compose ... up -d api`), and is not started here because
# both listen on the same port.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
DOCKER_DIR="$(cd "$(dirname "$0")" && pwd)"

if [ ! -f "$ROOT/.env" ]; then
  echo "  .env no encontrado — creando desde .env.example..."
  cp "$ROOT/.env.example" "$ROOT/.env"
  echo "  Edita $ROOT/.env antes de continuar si necesitas cambiar credenciales o puertos."
fi

echo "Levantando entorno de desarrollo..."
docker compose \
  -f "$DOCKER_DIR/docker-compose.yml" \
  --env-file "$ROOT/.env" \
  up -d --wait postgres redis pgadmin mailhog

# The ports as .env sets them, which may include a bind address such as 127.0.0.1:15432.
port() { sed -n "s/^$1=//p" "$ROOT/.env" | tail -n 1 | tr -d '"'"'"' \r'; }
show() { local value; value=$(port "$1"); [[ $value == *:* ]] && echo "$value" || echo "localhost:${value:-$2}"; }

echo ""
echo "Servicios disponibles:"
echo "  PostgreSQL  → $(show POSTGRES_PORT 5432)"
echo "  Redis       → $(show REDIS_PORT 6379)"
echo "  pgAdmin     → http://$(show PGADMIN_PORT 5050)"
echo "  MailHog UI  → http://$(show MAILHOG_UI_PORT 8025)"
echo "  MailHog SMTP→ $(show MAILHOG_SMTP_PORT 1025)"
