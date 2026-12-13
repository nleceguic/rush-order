# Build context: pwa/
# One image serves any domain: the container reads RUSH_DOMAIN when it starts and writes the API
# address into index.html and the CSP (see nginx/). Changing domain means restarting it, not
# rebuilding it.
#
# Build:  docker build -t rush-order-web:<version> .
# Run:    docker run -e RUSH_DOMAIN=example.org [-e RUSH_DEMO_MODE=true] rush-order-web:<version>

# ─── Stage: build ─────────────────────────────────────────────────────────────
FROM node:20-alpine AS build
WORKDIR /app

COPY package.json package-lock.json ./
RUN npm ci

COPY . .

# Mesa 1 of the demo restaurant, which the site's root opens.
ARG VITE_RESTAURANT_ID=DEMOTABLE001
# Markers nginx replaces when it serves index.html.
ENV VITE_API_URL=__RUSH_API_BASE_URL__ \
    VITE_DEMO_MODE=__RUSH_DEMO_MODE__ \
    VITE_RESTAURANT_ID=$VITE_RESTAURANT_ID

RUN npm run build

# ─── Stage: runtime (nginx sirviendo el build estático) ───────────────────────
FROM nginx:1.27-alpine AS runtime

ARG VERSION=dev
LABEL org.opencontainers.image.title="rush-order-web" \
      org.opencontainers.image.version="$VERSION"

COPY --from=build /app/dist /usr/share/nginx/html
RUN rm /etc/nginx/conf.d/default.conf
COPY nginx/default.conf.template nginx/security-headers.inc.template /etc/nginx/templates/
COPY nginx/05-require-domain.sh nginx/06-demo-mode.envsh /docker-entrypoint.d/

HEALTHCHECK --interval=30s --timeout=5s --start-period=10s --retries=3 \
  CMD wget -qO- http://127.0.0.1/healthz || exit 1

EXPOSE 80
