# Changelog

## [Unreleased]

## [1.0.5] - 2026-12-24

### Added

- The production Caddy also serves the `*.caddy` site files in `RUSH_CADDY_SITES_DIR`, a folder outside the checkout, for other services on the same host.

## [1.0.4] - 2026-12-24

### Added

- A staging stack for trying the app without the demo, beside production on the same host: its own database, at `app.staging.<domain>` and `api.staging.<domain>`, through the production Caddy (`infrastructure/staging`).

### Fixed

- Caddy mounts its folder instead of the Caddyfile alone, so it reads the Caddyfile of the version checked out rather than the one it started with.

## [1.0.3] - 2026-12-21

### Security

- Emails show names and other text people type as text. A guest's name with markup could put a link of theirs in the reservation email the restaurant sends.
- The platform administrator's address comes from `SEED_ADMIN_EMAIL`, by default `admin@<RUSH_DOMAIN>`, instead of a fixed address on a domain the deployment does not own. On start, an existing administrator moves to it.

## [1.0.2] - 2026-12-21

### Added

- The web app has a page to choose a new password from the reset email, and `/staff`, which explains that the staff sign in on the desktop app and links to the latest installers.
- STARTTLS for the mail server. `SMTP_SECURITY` takes `starttls` (the default, port 587), `tls` or `none`, and replaces `SMTP_USE_SSL`, which is no longer read: a server on port 465 needs `SMTP_SECURITY=tls`.

### Changed

- The public demo does not send password resets to its own staff, nor subscription emails, and refuses to change or cancel a subscription.

### Fixed

- Emails no longer link to pages the web app does not have, and neither does the way back from a subscription checkout.
- Asking for a password reset answers the same when the mail server fails as when the account does not exist.

## [1.0.1] - 2026-12-19

### Security

- The public `/health` only returns the overall status. The detail of each check stays inside the API's container.
- Cleared every `npm audit` advisory in the web app. Most were in development tooling; i18next 26 also reaches the app guests load.

### Changed

- The web app builds with Vite 8 and is tested and linted with Vitest 4 and ESLint 10.
- Node 24 (LTS) replaces Node 20 for the web app, the design tokens, CI and the web image's build stage. `.nvmrc` sets the version, and CI reads it from there.
- Radix UI, TanStack Query, lucide-react and Inter in the web app, and Avalonia 12.2.2 in the desktop app.
- `Frontend:BaseUrl` is the only setting behind email links, table QR codes and Stripe's return pages; `QrCode:BaseUrl` is gone. The API does not start without it, nor without `Redis:ConnectionString`, and a failed start exits with code 1.
- The weekly dependency scan keeps one open issue for npm and one for NuGet, and closes each when its scan comes back clean.

### Fixed

- After a subscription checkout, Stripe sends the owner back to the web app instead of the API.
- In development, links and QR codes point to the web app's real port, 5173.

## [1.0.0] - 2026-12-17

First stable version. It runs as a public demo at https://app.rushorder-noah.duckdns.org.

### Guest web app

- Table QR codes open a welcome screen and the menu with categories, allergens, diet filters and live availability.
- Dish sheet with options priced by the server, a note for the kitchen and a live total.
- One-screen cart with rounds on the table's bill, VAT-inclusive prices with the VAT breakdown, suggested dishes and loyalty points to redeem.
- Live order tracking over SignalR, with a web push notification when the order is ready.
- Calling the waiter and asking for the bill from the phone.
- Bill paid by card through Stripe, including Apple Pay and Google Pay, in full, in equal shares or by dish, with a tip; a rating after paying.
- Customer accounts with order history and "order again".
- Spanish, Catalan, English and French; installable as a PWA, with the visited menu readable offline.
- React 19, Tailwind CSS 4 and components built on the shared design tokens; AA contrast on every screen.

### Desktop app

- Built on Avalonia 12 for Windows and Linux.
- Terminal pairing and four-digit PIN sign-in, with screens by role.
- Home: today's sales, active orders, occupancy, average ticket, orders in progress, forecast against actual sales, alerts and upcoming reservations.
- Tables: live floor plan by zone, editable by owners and managers, with each table's bill.
- Orders: real-time board, new orders from the floor, cancelling with a reason, and charging a table in cash or by card, whole, in equal shares or by dish, with a tip.
- Kitchen: full-screen display by station with waiting colours, dishes struck off, recall of the last ticket, a sound for new orders and bump-bar keys.
- Menu: categories, availability and stock during service, and a dish editor with the 14 EU allergens, a photo and options.
- Offline queue in SQLite with conflict resolution; ESC/POS kitchen tickets and simplified invoices to a system, CUPS or network printer, or to PDF.
- Settings per terminal, including the new-order sound on every screen.
- Installers for Windows (Setup.exe) and Linux (AppImage) that update themselves between shifts.

### API and data

- Backend moved to .NET 10 and EF Core 10.
- Signed table sessions for guest ordering, revoked when a table's QR code is regenerated and rate-limited per table.
- Table bills paid in full, in equal shares or by dish, safe against two guests paying the same dish.
- Product option groups, waiter calls and bill requests, customer accounts and loyalty points.
- Home analytics endpoints, low stock alerts and late order alerts.
- The API serves requests as a restricted PostgreSQL role with Row-Level Security active; migrations, seeding, the demo reset and the platform admin panel use a separate owner connection.

### Deployment and operations

- Production on a single server with Docker Compose behind Caddy, with automatic certificates.
- A version tag publishes the images to GHCR and deploys them through a deploy gate that backs up the database, checks health and rolls back on its own.
- Health watch that reports outages on Telegram.
- Demo mode: nightly reset, recent orders created every hour, a banner in both apps, test-only payments, a `/demo` page with table QR codes and per-user limits for demo staff.

### Design

- Design tokens in `design/tokens.json`, generated for the web app and the desktop app; ember brand colour, Inter and JetBrains Mono.

### Tests and CI

- End-to-end suite on Playwright against the real API on a phone profile, in Chromium and WebKit, with accessibility checks and an offline run; Lighthouse CI on the menu.
- Desktop tests with Avalonia Headless on Windows and Linux.
- Patched vulnerable dependencies and base images.
