#!/usr/bin/env bash
# Generates a new RSA-4096 key pair for signing the API's JWTs, in a folder on the server.
#
# Usage: scripts/rotate-secrets.sh <secrets dir>
#
# Writes jwt-private.pem and jwt-public.pem with mode 600, owned by whoever runs it, in a folder
# with mode 700. The previous pair, if any, is kept beside them as *.pem.<UTC timestamp> so a
# rotation can be undone.
#
# The running API keeps the keys it loaded. To make it use the new pair:
#   docker compose -f docker-compose.prod.yml --env-file <env file> up -d --force-recreate api-keys api
# Every token signed with the old key stops validating then: staff sign in again, and guests'
# table sessions start over when they scan the QR code.

set -euo pipefail

if [ $# -ne 1 ] || [ -z "$1" ]; then
  echo "Usage: $0 <secrets dir>" >&2
  exit 2
fi

SECRETS_DIR="$1"
PRIVATE_KEY="${SECRETS_DIR}/jwt-private.pem"
PUBLIC_KEY="${SECRETS_DIR}/jwt-public.pem"
STAMP="$(date -u +%Y%m%dT%H%M%SZ)"

umask 077
mkdir -p "${SECRETS_DIR}"
chmod 700 "${SECRETS_DIR}"

# Generate into temporary files first: a failure halfway must not leave a private key without
# its public half, or no key at all.
TMP_PRIVATE="$(mktemp "${SECRETS_DIR}/.jwt-private.XXXXXX")"
TMP_PUBLIC="$(mktemp "${SECRETS_DIR}/.jwt-public.XXXXXX")"
trap 'rm -f "${TMP_PRIVATE}" "${TMP_PUBLIC}"' EXIT

openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:4096 -out "${TMP_PRIVATE}" 2>/dev/null
openssl pkey -in "${TMP_PRIVATE}" -pubout -out "${TMP_PUBLIC}" 2>/dev/null

for key in "${PRIVATE_KEY}" "${PUBLIC_KEY}"; do
  if [ -e "${key}" ]; then
    mv "${key}" "${key}.${STAMP}"
  fi
done

mv "${TMP_PRIVATE}" "${PRIVATE_KEY}"
mv "${TMP_PUBLIC}" "${PUBLIC_KEY}"
chmod 600 "${PRIVATE_KEY}" "${PUBLIC_KEY}"

echo "New JWT key pair in ${SECRETS_DIR}:"
ls -l "${PRIVATE_KEY}" "${PUBLIC_KEY}"
openssl pkey -in "${PRIVATE_KEY}" -noout -text 2>/dev/null | head -1
