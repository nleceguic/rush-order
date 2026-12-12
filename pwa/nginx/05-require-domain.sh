#!/bin/sh
# Without RUSH_DOMAIN the templates would render an API address and a CSP pointing nowhere, and the
# app would load and then fail on every call. Refuse to start instead.
set -eu
if [ -z "${RUSH_DOMAIN:-}" ]; then
    echo "RUSH_DOMAIN is not set: it is the base domain, for example example.org" >&2
    exit 1
fi
