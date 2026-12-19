# Rush Order

[![CI](https://github.com/nleceguic/rush-order/actions/workflows/ci.yml/badge.svg)](https://github.com/nleceguic/rush-order/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![Avalonia 12](https://img.shields.io/badge/Avalonia-12-8B44AC)
![React 19](https://img.shields.io/badge/React-19-61DAFB?logo=react&logoColor=white)
![PostgreSQL 16](https://img.shields.io/badge/PostgreSQL-16-4169E1?logo=postgresql&logoColor=white)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

Rush Order is an ordering system for small restaurants: guests order and pay from their phone after scanning the table's QR code, and the floor staff and the kitchen follow every order on a desktop app that updates in real time. I built it as a multi-tenant SaaS, so one deployment can serve several restaurants, each isolated from the others.

- **Live demo:** https://app.rushorder-noah.duckdns.org
- **Try it from a phone:** https://app.rushorder-noah.duckdns.org/demo shows the QR codes of three demo tables

The demo restaurant resets every night at 04:00 (Madrid time). Payments only accept [Stripe test cards](https://docs.stripe.com/testing), such as `4242 4242 4242 4242`. The desktop installers attached to each [release](https://github.com/nleceguic/rush-order/releases) connect to the demo as its terminal; every staff member's PIN is `1234`.

## Screenshots

### Customer web app

Taken on a 390 × 844 phone from a local run of the seeded demo restaurant. `npm run screenshots` in `pwa/` takes them again.

| Welcome | Menu | Dish |
|---|---|---|
| ![Welcome screen of the table](docs/screenshots/pwa-landing.png) | ![Menu with diet filters](docs/screenshots/pwa-menu.png) | ![Dish with allergens, portions and live total](docs/screenshots/pwa-product.png) |
| **Cart** | **Tracking** | **Pay** |
| ![Cart with VAT breakdown](docs/screenshots/pwa-cart.png) | ![Live order tracking](docs/screenshots/pwa-tracking.png) | ![Bill split in equal shares with a tip](docs/screenshots/pwa-pay.png) |

The demo dishes show a placeholder instead of a photo: the seed points them at loremflickr.com, which was failing when I took these.

### Desktop app

Taken at 1440 × 900 from a local run of the seeded demo restaurant.

| Shift start | Home |
|---|---|
| ![Staff picker and PIN pad](docs/screenshots/desktop-login.png) | ![Home with today's sales, orders in progress and alerts](docs/screenshots/desktop-home.png) |
| **Tables** | **Orders** |
| ![Floor plan with table states and the bill of the selected table](docs/screenshots/desktop-tables.png) | ![Orders board by status](docs/screenshots/desktop-orders.png) |
| **Kitchen** | |
| ![Kitchen display with waiting times](docs/screenshots/desktop-kitchen.png) | |

## What it does

**Guests (web app).** Scanning the table's QR code opens the menu with categories, allergens and diet filters, in Spanish, Catalan, English or French. Guests order without an account: the QR starts a short-lived signed table session that the app renews on its own. They can add rounds, follow each order live, call the waiter, ask for the bill and pay by card through Stripe, whole, in equal shares or by dish, with a tip; whatever they leave unpaid, the staff charge at the table. The cart suggests dishes from pairing rules the restaurant sets. Signed-in guests also get their order history and loyalty points they can spend in the cart. It installs as a PWA and keeps the menu readable offline.

**Staff (desktop app, Windows and Linux).** Each machine is paired once as a restaurant terminal; after that, staff start their shift with a four-digit PIN and see the screens their role needs.

- Home: today's sales, active orders, occupancy, average ticket, orders in progress, today's forecast against what has sold, what needs attention and the next reservations.
- Tables: the floor plan by zone with live states; owners and managers move, resize and reshape tables.
- Orders: a board fed over SignalR, with new orders taken on the floor, cancelling with a reason, and charging a table's bill in cash or by card, whole, in equal shares or by dish, with a tip.
- Kitchen: a full-screen display by station with waiting colours, dishes struck off as they are done, recall of the last ticket, a sound for new orders and bump-bar keys.
- Menu: categories, availability and stock edited during service, and a dish editor with the 14 EU allergens, a photo and options.
- Orders and status changes made without a network wait in a local SQLite queue and go out in order when it comes back, with a dialog for conflicts.
- Kitchen tickets and simplified invoices print as ESC/POS through the system printer, CUPS or a network printer on port 9100, or as a PDF when there is no printer.
- A new version downloads in the background and installs when a shift ends, never during one.

**Backend.** JWT sign-in with refresh tokens and optional TOTP MFA, Stripe payments and webhooks, web push when an order is ready, a demand forecast built from order history and public holidays, kitchen load alerts and a weekly summary email. The API also has endpoints for tenant onboarding, Stripe subscription plans, A/B experiments and a platform admin; none of them has a screen yet.

## Architecture

```mermaid
flowchart LR
    subgraph Clients
        Guest["Guest phone<br/>web app (React PWA)"]
        Terminal["Restaurant terminal<br/>desktop app (Avalonia)"]
    end

    subgraph VPS["VPS · Docker Compose"]
        Caddy["Caddy<br/>reverse proxy, TLS"]
        Web["nginx<br/>web app"]
        API["ASP.NET Core API<br/>REST + SignalR"]
        PG[("PostgreSQL 16<br/>RLS policies")]
        Redis[("Redis 7<br/>cache, SignalR backplane")]
        Gate["deploy gate<br/>backup, health check, rollback"]
    end

    subgraph GitHub
        CI["GitHub Actions"]
        GHCR["GHCR images"]
        Releases["Releases<br/>Setup.exe, AppImage"]
    end

    Guest -- "HTTPS / WSS app.&lt;domain&gt;" --> Caddy
    Terminal -- "HTTPS / WSS api.&lt;domain&gt;" --> Caddy
    Caddy --> Web
    Caddy --> API
    API --> PG
    API --> Redis
    Stripe["Stripe"] -- webhooks --> Caddy

    CI -- "tag v*: build and push" --> GHCR
    CI -- "tag v*: deploy over SSH" --> Gate
    Gate -- pull --> GHCR
    Gate -- "start / roll back" --> API
    CI -- "tag v*: draft release" --> Releases
    Releases -. "update between shifts" .-> Terminal
```

The backend follows Clean Architecture in four projects: `Domain` (entities and their rules), `Application` (commands, queries and the interfaces it needs), `Infrastructure` (EF Core, Dapper, Stripe, email, SignalR, background jobs) and `API` (controllers, middleware, hubs).

```
backend/         ASP.NET Core API and its tests
desktop/         Avalonia app (Avalonia), API and offline clients (Core), tests, pack.sh
pwa/             React web app, unit and end-to-end tests
design/          design tokens and the scripts that generate them for both apps
infrastructure/  local Docker stack, deploy gate and health watch, Terraform for Azure
docs/            deployment, testing guide, design system, disaster recovery, design notes
```

### Why I built it this way

**Clean Architecture.** `Domain` depends on nothing but MediatR's notification marker, and `Application` owns every interface that `Infrastructure` implements. When I moved the analytics reads to Dapper and added Stripe, web push and the email providers, only `Infrastructure` and its registrations changed.

**CQRS with MediatR.** Commands and queries are grouped by feature (`Orders`, `Tables`, `Kitchen`, `Payments`, …) rather than by layer, and every command goes through a validation pipeline. Writes and reads have different needs, and separating them let me pick the data access for each one.

**EF Core for writes, Dapper for analytics.** Commands load aggregates through EF Core so the entities enforce their own transitions (which order states can follow which) and change tracking does the rest. The home dashboard, the forecast, recommendations and the weekly summary are aggregate reads over many rows; I write those in SQL with Dapper and cache the hot ones in Redis.

**Row-Level Security.** Each tenant's rows carry a `TenantId`, and EF Core global query filters scope every query to the tenant in the token. The API serves requests as `rushorder_app`, a PostgreSQL role with Row-Level Security active: the tenant is set before each query, and the policies hide other tenants' rows even from a query that skips the EF Core filters. Migrations, seeding, the demo reset and the platform admin panel use a separate owner connection, which the policies do not restrict. Integration tests connect as `rushorder_app` and check that it cannot read or write another tenant's rows. [`docs/deployment.md`](docs/deployment.md) (in Spanish) describes both connections.

**Signed table session.** A table's QR code only carries the table's code. Scanning it gets a short-lived token signed by the API and scoped to that table and tenant, which is all a guest needs to order, add rounds and pay. Regenerating the QR revokes every open session of that table, and order creation is rate-limited per table, so a photo of a QR code stops working once the restaurant decides.

**PIN login on paired terminals.** A restaurant terminal is a shared machine, and nobody types an email and password in the middle of service. An owner or manager pairs the machine once; from then on staff pick their name and type a four-digit PIN, and the API only accepts PINs from a paired terminal, locks after repeated failures and limits requests per user and address.

**Shared design tokens.** `design/tokens.json` is the single source for colours, type, spacing and radii. A Style Dictionary script generates the CSS and TypeScript for the web app and the Avalonia resource dictionary for the desktop app, and CI fails if the generated files are out of date, so the two apps cannot drift apart. [`docs/design-system.md`](docs/design-system.md) describes it.

**Deployment with rollback.** A version tag builds the API and web images, pushes them to GHCR and asks the server's deploy gate to run them. The gate is the only command the workflow's SSH key can run: it backs up the database, starts the new version, waits for `/health` through Caddy and returns to the previous version on its own if the new one does not come up. The same tag builds the desktop installers.

## Tech stack

| Area | Technology |
|---|---|
| API | .NET 10, ASP.NET Core controllers, SignalR |
| Application | MediatR, FluentValidation, Mapster |
| Data | EF Core 10 with Npgsql, Dapper, PostgreSQL 16, Redis 7 |
| Auth | JWT signed with RSA, refresh tokens, BCrypt, TOTP (Otp.NET) |
| Integrations | Stripe.net, web push (VAPID), SendGrid or SMTP, QuestPDF, ClosedXML |
| Observability | Serilog, OpenTelemetry, health checks (`/health`, `/health/ready`, `/health/detailed`) |
| Web app | Node.js 24 (build and tooling), React 19, TypeScript (strict), Vite 8, Tailwind CSS 4, TanStack Query 5, Zustand, i18next, vite-plugin-pwa (Workbox), Stripe Elements |
| Desktop app | Avalonia 12, CommunityToolkit.Mvvm, SQLite, Velopack |
| Tests | xUnit, FluentAssertions, Moq, Bogus, Testcontainers, Respawn, Avalonia Headless, Vitest, Testing Library, Playwright, axe-core, Lighthouse CI |
| Delivery | Docker Compose, Caddy, GitHub Actions, GHCR, Trivy, Terraform for Azure (kept, not in use) |

## Running it locally

You need the .NET 10 SDK (pinned in `global.json`), Node.js 24 and Docker with Compose.

```bash
git clone https://github.com/nleceguic/rush-order.git
cd rush-order

# PostgreSQL, Redis, pgAdmin and MailHog
cp .env.example .env
bash infrastructure/docker/start-dev.sh

# API on http://localhost:5143 (Swagger at /swagger)
cd backend/src/RushOrder.API
ASPNETCORE_ENVIRONMENT=Development dotnet run
```

On first start the API applies the migrations and seeds the demo restaurant, "El Rincón del Chef":

| Role | Email | Password | PIN |
|---|---|---|---|
| Owner | `owner@demo.com` | `Demo1234!` | `1234` |
| Manager | `manager@demo.com` | `Demo1234!` | `1234` |
| Waiter | `waiter@demo.com` | `Demo1234!` | `1234` |
| Kitchen | `kitchen@demo.com` | `Demo1234!` | `1234` |
| Platform admin | `admin@rushorder.app` | `Admin1234!` | |

```bash
# Web app on http://localhost:5173; .env.example already points at a seeded table's QR code
cd pwa
cp .env.example .env
npm ci
npm run dev

# Desktop app; on first start, pair it with the owner or manager account above
dotnet run --project desktop/src/RushOrder.Desktop.Avalonia
```

The desktop app reads `ApiBaseUrl` from `appsettings.json` (`http://localhost:5143`); `RUSHORDER_ApiBaseUrl` or `--ApiBaseUrl` overrides it. Its pairing, offline queue and logs live in `%LOCALAPPDATA%\RushOrder` on Windows and `~/.local/share/RushOrder` on Linux. If the dev ports clash with something else, they are in `.env`, and the API then needs `Database__ConnectionString`, `Redis__ConnectionString` and `Smtp__Port` to match.

[`docs/testing-guide.md`](docs/testing-guide.md) (in Spanish) walks through a full service with the three apps, in PowerShell and bash.

## Tests

```bash
# Without Docker: Domain, Application and the desktop app
dotnet test rush-order.sln -c Release --filter "FullyQualifiedName!~IntegrationTests"

# Everything, including the API integration tests on Testcontainers (Docker must be running)
dotnet test rush-order.sln -c Release

# Web app: lint, types, unit tests and build
cd pwa && npm run lint && npm run type-check && npm run test:ci && npm run build
```

On my Windows machine, on 16 December 2026 (the web app on 19 December):

| Suite | Result |
|---|---|
| `RushOrder.Domain.Tests` | 178 passed |
| `RushOrder.Application.Tests` | 221 passed |
| `RushOrder.API.IntegrationTests` | 202 passed |
| `RushOrder.Desktop.Avalonia.Tests` | 350 passed, 1 skipped (Linux only) |
| Web app (Vitest, Node 24) | 296 passed |

Across the backend suites, line coverage is 71.2 % for `Domain`, `Application` and `Infrastructure` together, leaving out the generated EF Core migrations. CI measures it the same way and fails a push under 70 %. CI runs the desktop tests on Windows and Linux; one test only applies to Linux and another only to Windows, and each skips itself on the other system.

The end-to-end suite (Playwright, Chromium and WebKit on a 390 × 844 phone) walks a whole visit against a production build and the real API: QR, menu, dish, cart, kitchen, live tracking and card payment, with axe on every screen, an order placed with the keyboard alone and the menu read offline. It needs the API running in Development; card payments also need Stripe test keys and `stripe listen` forwarding webhooks, and are skipped without them.

```bash
cd pwa
npm run build
API_PROXY_TARGET=http://localhost:5143 npx vite preview --port 4173 &
BASE_URL=http://localhost:4173 API_BASE_URL=http://localhost:5143 \
  npx playwright test --config=tests/e2e/playwright.config.ts --project=chromium --project=webkit
```

CI runs all of this on every push, plus Lighthouse CI on the menu, a Trivy scan of the images and an audit of the dependencies that ship.

## Deployment

The demo runs on a single VPS with `docker-compose.prod.yml`: Caddy in front with Let's Encrypt certificates for `app.<domain>` and `api.<domain>`, the API, the web app, PostgreSQL and Redis, each with memory and CPU limits and only Caddy publishing ports. One `RUSH_DOMAIN` variable drives every address, so the same images serve any domain.

Pushing a `v*` tag deploys it through the deploy gate described above and builds the desktop installers into a draft GitHub release; installed terminals only see the new version once I publish that draft. A cron job checks `/health` every five minutes and messages me on Telegram after two failures in a row.

[`docs/deployment.md`](docs/deployment.md) (in Spanish) covers a deployment from scratch, Stripe, the demo mode and rollback; [`docs/runbooks/disaster-recovery.md`](docs/runbooks/disaster-recovery.md) covers backups and restores. `infrastructure/terraform/` describes an Azure alternative that I no longer deploy.

## What I would do next

The full list is in the [roadmap issues](https://github.com/nleceguic/rush-order/issues?q=is%3Aissue+is%3Aopen+label%3Aroadmap). These come first:

- **[Reservations](https://github.com/nleceguic/rush-order/issues/132).** The API takes them and Home lists the next ones, but there is no screen yet to manage them or seat a reservation at a table.
- **[Reports](https://github.com/nleceguic/rush-order/issues/136).** Sales, dishes and staff over any period, with export, instead of only today's figures on Home.
- **[Recommendations with machine learning](https://github.com/nleceguic/rush-order/issues/137).** Replace the pairing rules the restaurant writes by hand with a model trained on order history; [`docs/product/recommendations-ml-plan.md`](docs/product/recommendations-ml-plan.md) has the plan.
- **[POS integration](https://github.com/nleceguic/rush-order/issues/138).** Send charged bills to the restaurant's existing point-of-sale or fiscal system.
- **[Own domain](https://github.com/nleceguic/rush-order/issues/139).** Move the demo from DuckDNS to a domain of my own; only `RUSH_DOMAIN` and the DNS records change.

## License

[MIT](LICENSE)
