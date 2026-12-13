# Rush Order

> A multi-tenant SaaS platform for restaurants that runs the full order lifecycle — from a customer scanning a table's QR code to the kitchen marking a dish ready — across three coordinated clients kept in sync in real time.

[![CI](https://github.com/nleceguic/rush-order/actions/workflows/ci.yml/badge.svg)](https://github.com/nleceguic/rush-order/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)
![React 18](https://img.shields.io/badge/React-18-61DAFB?logo=react&logoColor=white)
![TypeScript](https://img.shields.io/badge/TypeScript-5.5-3178C6?logo=typescript&logoColor=white)
![PostgreSQL 16](https://img.shields.io/badge/PostgreSQL-16-4169E1?logo=postgresql&logoColor=white)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

Rush Order targets independent restaurants that need one system covering three audiences at once: the **diner** ordering from their table via a PWA, **waitstaff and kitchen** running the floor from a desktop app for Windows and Linux, and the **owner/manager** who needs occupancy, demand and revenue visibility without a separate BI tool. The backend is a Clean Architecture + CQRS system (.NET 10, MediatR, EF Core + Dapper) with tenant isolation enforced at the PostgreSQL row level — not only in application code — because it's built to host more than one restaurant.

## Screenshots

The customer web app on a 390 × 844 phone, from a local run of the seeded demo tenant ("El Rincón del Chef"). `npm run screenshots` in `pwa/` captures them again.

| Welcome | Menu | Dish |
|---|---|---|
| ![Welcome screen of the table](docs/screenshots/pwa-landing.png) | ![Menu with diet filters](docs/screenshots/pwa-menu.png) | ![Dish with allergens, portions and live total](docs/screenshots/pwa-product.png) |
| **Cart** | **Tracking** | **Pay** |
| ![Cart with VAT breakdown](docs/screenshots/pwa-cart.png) | ![Live order tracking](docs/screenshots/pwa-tracking.png) | ![Bill split in equal shares with a tip](docs/screenshots/pwa-pay.png) |

The demo dishes show a placeholder instead of a photo: the seed points them at loremflickr.com, which was failing when I took these.

> I haven't captured the desktop app yet. The screens I want to add next are **Dashboard**, **Orders Kanban**, **Kitchen Display (KDS)**, **Floor Plan** and **Login**.

## Features

### Customer PWA (React)
- QR-scoped public menu with categories, allergen tags, and popularity/dietary badges
- Guests order without an account: scanning the table QR opens a short-lived signed table session that the PWA renews on its own, and asks them to scan again only when it really ends
- Multi-step cart with per-item and per-order notes
- Product recommendations ("You might also like") from manually-configured pairing rules resolved via SQL co-occurrence — not ML yet (see [Roadmap](#roadmap))
- A/B-gated cart nudge and pre-checkout upsell banners
- Checkout via Stripe or cash-on-delivery
- Live order tracking screen over SignalR
- Post-order rating prompt
- Authenticated profile, order history, and a loyalty dashboard with points redemption
- Installable PWA: Workbox runtime caching (menu API, product images, fonts), custom install-prompt banner
- i18n-ready (i18next)

### Desktop app — waitstaff & kitchen (Avalonia, Windows and Linux)
- Each machine is paired once as a restaurant terminal; staff then start their shift with a four-digit PIN and see the screens their role needs
- Inicio: today's sales, active orders, occupancy and average ticket, orders in progress, today's forecast against what has sold, what needs attention, upcoming reservations and kitchen pace
- Floor plan by zone with live table states; owners and managers move, resize and reshape tables
- Orders board fed over SignalR: new orders from the floor, cancelling with a reason, and charging a table's bill in cash or by card, whole, in equal shares or by dish, with a tip
- Kitchen display on the whole screen: stations, waiting colours, dishes struck off on the terminal, recalling the last ticket, a sound for new orders and bump-bar keys
- Menu management: categories, availability and stock edited inline during service, and a dish editor with the 14 EU allergens, a photo and options
- Offline queue: orders and status changes made without a network are kept in SQLite and sent in order when it comes back, with a dialog for conflicts
- ESC/POS kitchen tickets and simplified invoices through the system printer, CUPS or a network printer on port 9100, or a PDF when there is no printer
- Installers for both systems; a new version downloads in the background and installs when a shift ends, never during one

### Platform / backend
- Real multi-tenancy: tenant resolved from the JWT, enforced twice — EF Core global query filters *and* PostgreSQL Row-Level Security as a second, database-level layer
- Anonymous table sessions: a signed token scoped to one table carries the tenant, so guest orders, rounds, status and payments still run under Row-Level Security; regenerating a table QR revokes its sessions, and order creation is rate-limited per table
- JWT auth (RSA-signed access + refresh tokens), BCrypt password hashing, TOTP-based MFA
- Stripe-backed subscription plans with plan-limit enforcement middleware, plus a self-serve tenant onboarding flow
- Platform admin panel for managing tenants and subscriptions
- Weekly insights email job (SendGrid) and transactional email via SMTP (MailHog in dev)
- Demand forecasting engine using order history plus a public holiday calendar, feeding both the desktop "AI panel" and the forecasting API

## Architecture

### Repository layout

```
rush-order/
├── backend/
│   ├── src/
│   │   ├── RushOrder.Domain/          # Entities, value objects, domain events — no external deps
│   │   ├── RushOrder.Application/     # CQRS: Commands/Queries/DTOs per feature module (MediatR)
│   │   ├── RushOrder.Infrastructure/  # EF Core, Dapper, JWT/TOTP, SignalR hubs, external services
│   │   └── RushOrder.API/             # ASP.NET Core Controllers, middleware, Swagger
│   └── tests/                         # Domain.Tests, Application.Tests, API.IntegrationTests
├── desktop/
│   ├── src/RushOrder.Desktop.Avalonia/  # Views, view models and styles
│   ├── src/RushOrder.Desktop.Core/      # API and SignalR clients, offline queue, printing
│   └── pack.sh                          # Builds the installer for the current system
├── pwa/                                # Vite + React 18 + TypeScript
├── infrastructure/
│   ├── docker/                        # Local dev docker-compose (Postgres, Redis, pgAdmin, MailHog)
│   └── terraform/                     # Azure IaC — dev/staging/prod
└── .github/workflows/                 # CI + CD pipelines
```

### Request flow

```mermaid
flowchart TD
    PWA["Customer PWA<br/>React + Vite"]
    Desktop["Desktop app<br/>Avalonia — waitstaff & kitchen"]

    subgraph API_HOST["RushOrder.API — ASP.NET Core"]
        Controllers["Controllers (15)"]
        Hubs["SignalR Hubs<br/>RestaurantHub · OrderTrackingHub"]
    end

    subgraph APP["RushOrder.Application — CQRS"]
        Commands["Commands (56)"]
        Queries["Queries (38)"]
        Behaviors["MediatR pipeline<br/>FluentValidation"]
    end

    Domain["RushOrder.Domain<br/>21 entities, invariants, domain events"]

    subgraph INFRA["RushOrder.Infrastructure"]
        EFCore["EF Core<br/>transactional writes/reads"]
        Dapper["Dapper<br/>read-only analytics repos"]
        External["Stripe · SendGrid/SMTP · QRCoder · QuestPDF/ClosedXML"]
    end

    PWA -- "HTTPS REST (/api/v1)" --> Controllers
    PWA -- WebSocket --> Hubs
    Desktop -- "HTTPS REST" --> Controllers
    Desktop -- WebSocket --> Hubs

    Controllers --> Commands
    Controllers --> Queries
    Hubs --> Commands

    Commands --> Behaviors --> Domain
    Queries --> Domain

    Domain -. "interfaces implemented by" .-> INFRA

    EFCore --> Postgres[("PostgreSQL 16<br/>Row-Level Security per tenant")]
    Dapper --> Postgres
    INFRA --> Redis[("Redis 7<br/>cache + SignalR backplane")]
```

### Why it's built this way

**Clean Architecture.** `Domain` has no external dependencies; `Application` depends only on `Domain` and defines the interfaces (repositories, `IEmailService`, `IPaymentGateway`, …) that `Infrastructure` implements; `API` wires everything together at the edge. In practice this meant the switch from a single ORM to a mixed EF Core/Dapper persistence strategy, and the addition of Stripe/SendGrid, never touched `Domain` or the shape of a single `Command`/`Query` — only `Infrastructure` and its DI registration changed.

**CQRS with MediatR.** 56 commands and 38 queries are organized into 18 vertical feature modules (`Orders`, `Menu`, `Forecasting`, `Subscriptions`, …) instead of by technical layer. Commands go through EF Core so aggregate invariants and change-tracking apply; read-heavy, non-transactional queries — demand forecasting, recommendations, weekly insights, A/B experiment stats — bypass EF Core's tracking overhead and query PostgreSQL directly through Dapper. This is a deliberate split by access pattern, not an accident of two ORMs coexisting.

**Domain.** Entities own their own state transitions (e.g. what order-status transitions are legal) instead of leaving that logic to be re-implemented in a controller or a service. `RushOrder.Domain` compiles against nothing but MediatR's `INotification` marker for domain events.

**Infrastructure.** All persistence and every external integration (Stripe, SendGrid/MailKit, QRCoder, ClosedXML, QuestPDF) sit behind interfaces owned by `Application`. Multi-tenancy is the clearest example of this layering: `CurrentTenantService` resolves the tenant from a JWT claim, EF Core applies a global query filter by `TenantId` across persistence classes, and a dedicated migration turns on PostgreSQL Row-Level Security as a second enforcement layer below the application code.

## Tech Stack

| Layer | Technology |
|---|---|
| Backend runtime | .NET 10 LTS (SDK `10.0.x` via `global.json`) |
| API | ASP.NET Core, Controllers (not Minimal APIs) |
| Architecture | Clean Architecture — Domain / Application / Infrastructure / API |
| CQRS / Mediator | MediatR 12.5 |
| Validation | FluentValidation |
| Mapping | Mapster |
| ORM — transactional | EF Core 10 + Npgsql provider (12 migrations) |
| ORM — analytics reads | Dapper (forecasting, recommendations, experiments) |
| Database | PostgreSQL 16 (Row-Level Security) |
| Cache / real-time backplane | Redis 7 |
| Real-time | SignalR (`RestaurantHub`, `OrderTrackingHub`) |
| Auth | JWT (RSA-signed) + refresh tokens + BCrypt + TOTP MFA (`Otp.NET`) |
| Payments | Stripe.net (checkout, webhooks, subscriptions) |
| Email | SendGrid + MailKit/SMTP |
| Export | ClosedXML (Excel), QuestPDF (PDF) |
| Observability | OpenTelemetry + Azure Monitor, Serilog, correlation IDs, `/health`, `/health/ready`, `/health/detailed` |
| Backend testing | xUnit, Moq, FluentAssertions, Bogus, Testcontainers (Postgres/Redis), Respawn |
| Frontend | React 18 + Vite 5 + TypeScript (strict) |
| Data fetching | TanStack Query 5 |
| Client state | Zustand 4 |
| HTTP client | Axios (JWT injection, single-flight refresh, retry with backoff) |
| Styling | Tailwind CSS 3 on design tokens generated from `design/tokens.json` ([design system](docs/design-system.md)) |
| PWA | vite-plugin-pwa / Workbox |
| i18n | i18next |
| Frontend testing | Vitest + Testing Library (unit), Playwright + axe-core (E2E, Chromium and WebKit), Lighthouse CI |
| Desktop | Avalonia 12 and CommunityToolkit.Mvvm on .NET 10, for Windows and Linux |
| Desktop offline storage | SQLite (`Microsoft.Data.Sqlite`) |
| Desktop installers and updates | Velopack (Setup.exe and AppImage, from GitHub Releases) |
| Containers | Docker, Docker Compose (dev + prod) |
| IaC | Terraform — Azure (App Service, PostgreSQL, Redis, Key Vault, Service Bus, Static Web Apps, Storage, Monitor) |
| CI/CD | GitHub Actions (build/test/coverage gate, lint/typecheck, Lighthouse CI, Trivy image scan, OWASP ZAP DAST) |

## Getting Started

### Prerequisites

| Tool | Version | Needed for |
|---|---|---|
| .NET SDK | 10.0 (pinned in `global.json`) | backend, desktop, tests |
| Node.js | 20 LTS | PWA |
| Docker + Docker Compose | 24+ / 2.x | PostgreSQL, Redis |

```bash
git clone https://github.com/nleceguic/rush-order.git
cd rush-order
```

### 1. Infrastructure

```bash
cp .env.example .env
bash infrastructure/docker/start-dev.sh
```

Starts PostgreSQL 16, Redis 7, pgAdmin and MailHog, and prints where each one listens.

The ports are in `.env`, and a value such as `127.0.0.1:15432` also binds them to one address. The API's development settings expect PostgreSQL on 5432, Redis on 6379 and SMTP on 1025: if I move them, I start the API with `Database__ConnectionString`, `Redis__ConnectionString` and `Smtp__Port` pointing at the new ones. The containers have fixed names (`rushorder_*`), so a second copy of the stack on the same machine needs those renamed in a compose override.

### 2. Backend API

```bash
cd backend/src/RushOrder.API
ASPNETCORE_ENVIRONMENT=Development dotnet run
```

On first run, a hosted `DatabaseInitializer` applies every pending EF Core migration and seeds a full demo tenant automatically — no manual `dotnet ef database update` needed.

```bash
curl http://localhost:5143/health
```

Swagger UI: http://localhost:5143/swagger

Seeded demo accounts (tenant "El Rincón del Chef"):

| Role | Email | Password |
|---|---|---|
| Owner | `owner@demo.com` | `Demo1234!` |
| Manager | `manager@demo.com` | `Demo1234!` |
| Waiter | `waiter@demo.com` | `Demo1234!` |
| Kitchen | `kitchen@demo.com` | `Demo1234!` |
| Platform admin | `admin@rushorder.app` | `Admin1234!` |

### 3. Customer PWA

```bash
cd pwa
cp .env.example .env   # already points at the seed's fixed demo table QR code
npm install
npm run dev
```

Open http://localhost:5173 to see the demo restaurant's public menu.

### 4. Desktop app

The desktop app runs on Windows 10 and 11 and on 64-bit Linux desktops. From source:

```bash
dotnet run --project desktop/src/RushOrder.Desktop.Avalonia
```

It talks to the API at `ApiBaseUrl` in `appsettings.json`, next to the executable (`http://localhost:5143` by default). An environment variable (`RUSHORDER_ApiBaseUrl`) or the command line (`--ApiBaseUrl https://…`) overrides it. The release installers also carry an `appsettings.Demo.json`, written by the release workflow, with the demo's address and its terminal token: with it the app connects to the public demo as its terminal without pairing.

On first start the app asks to pair the machine as a terminal: sign in with the owner or manager account above and give the terminal a name. After that each person starts their shift with their PIN; every seeded staff member uses `1234`. The pairing, the offline queue and the logs live in `%LOCALAPPDATA%\RushOrder` on Windows and `~/.local/share/RushOrder` on Linux.

**Installing it.** Each GitHub Release carries `RushOrderDesktop-win-Setup.exe` and `RushOrderDesktop.AppImage`. Both include the .NET runtime. Setup.exe installs for the current user without asking for administrator rights; on Linux, make the AppImage executable and run it. It also needs ICU, libICE, libSM and fontconfig, which every common desktop distribution already has (on Ubuntu, `libicu74 libice6 libsm6 libfontconfig1`). Where FUSE is not available, as in a container, set `APPIMAGE_EXTRACT_AND_RUN=1`.

**Updates.** When it starts, an installed copy looks for a newer release on GitHub and downloads it in the background. It installs it and reopens when a shift ends, whether someone closes it or it closes for inactivity, so it never restarts in the middle of service. A copy run from source does not update itself.

**Releasing.** `desktop/pack.sh 1.2.3` builds the installer for the system it runs on in `desktop/releases/`. Pushing a tag such as `v1.2.3` builds both on GitHub Actions and attaches them to a draft release; installed copies only see the new version once I publish that draft.

> I ran steps 1–3 against this repository; the screenshots above come from that run.

## Configuration

No secrets are committed. Two example files define the required variables:

- **`.env.example`** — local dev, used by `infrastructure/docker/docker-compose.yml` and the backend.
- **`.env.production.example`** — production, used with `docker-compose.prod.yml`.

```bash
# .env.example (dev)
POSTGRES_DB= POSTGRES_USER= POSTGRES_PASSWORD= POSTGRES_PORT=
REDIS_PORT=
PGADMIN_EMAIL= PGADMIN_PASSWORD= PGADMIN_PORT=
MAILHOG_SMTP_PORT= MAILHOG_UI_PORT=
ASPNETCORE_ENVIRONMENT= API_PORT=
JWT_KEY= JWT_ISSUER= JWT_AUDIENCE= JWT_EXPIRY_MINUTES=
```

```bash
# .env.production.example (prod — copied outside the checkout, chmod 600)
RUSH_DOMAIN= ACME_EMAIL=                                   # required — every public address derives from RUSH_DOMAIN
RUSH_VERSION= RUSH_IMAGE_PREFIX= RUSH_SECRETS_DIR=         # image tag, registry prefix, JWT key folder
POSTGRES_DB= POSTGRES_USER= POSTGRES_PASSWORD= REDIS_PASSWORD=
JWT_ISSUER= JWT_AUDIENCE=
STRIPE_SECRET_KEY= STRIPE_PUBLISHABLE_KEY= STRIPE_WEBHOOK_SECRET=   # required — see note below
SEED_DEMO_TENANT= SEED_DEMO_STAFF_PASSWORD=                # optional demo restaurant
VAPID_SUBJECT= VAPID_PUBLIC_KEY= VAPID_PRIVATE_KEY=        # optional — npx web-push generate-vapid-keys
SMTP_HOST= SMTP_PORT= SMTP_USE_SSL= SMTP_USERNAME= SMTP_PASSWORD= SMTP_FROM_NAME= SMTP_FROM_ADDRESS= SMTP_ADMIN_EMAIL=  # optional
APPINSIGHTS_CONNECTION_STRING=   # optional
```

The three Stripe variables are enforced by startup validation — the API refuses to start in a non-Development environment without them (if you start the backend with `ASPNETCORE_ENVIRONMENT` unset, it throws an `OptionsValidationException` for the missing connection string and Stripe key on boot). Web push, SMTP and Application Insights degrade gracefully — if unset, the relevant service logs a warning and no-ops instead of failing startup.

`STRIPE_WEBHOOK_SECRET` comes from the webhook endpoint created in the Stripe Dashboard, pointing at `https://<api-host>/api/v1/payments/webhook`. Create that endpoint with API version `2024-09-30.acacia`, the version Stripe.net is pinned to. The API accepts `payment_intent.*` events of any version, but it refuses invoice and subscription events of another version with a 400 so that Stripe retries them, because newer versions moved fields those handlers read.

## Running the tests

```bash
# Backend — Domain + Application (no Docker required)
dotnet test rush-order.sln -c Release --filter "FullyQualifiedName!~IntegrationTests"

# Backend — full suite including API integration tests (Testcontainers spins up
# ephemeral Postgres/Redis containers — requires a running Docker daemon)
dotnet test rush-order.sln -c Release
```

On my machine `Domain.Tests` passes 178/178 and `Application.Tests` 205/205 (xUnit, FluentAssertions, Bogus fakers). `RushOrder.Desktop.Avalonia.Tests` passes 333 tests on Linux and skips one that only applies to Windows (on Windows it is the Linux file-permissions test that is skipped); CI runs it on Windows and Linux. With Docker running, `API.IntegrationTests` passes 62/62, including the anonymous QR order flow run as the restricted `rushorder_app` role so Row-Level Security applies.

```bash
# PWA — unit tests (Vitest + Testing Library)
cd pwa && npm run test:ci

# PWA — end to end (Playwright) against a production build and the real API, on a
# 390 × 844 phone in Chromium and WebKit. Start the API (Development seeds the demo
# tenant; DisableRateLimit=true lets the journeys run at full speed), then:
npm run build
API_PROXY_TARGET=http://localhost:5143 npx vite preview --port 4173 &
BASE_URL=http://localhost:4173 API_BASE_URL=http://localhost:5143 \
  npx playwright test --config=tests/e2e/playwright.config.ts --project=chromium --project=webkit
```

The end-to-end suite walks the whole visit (QR → menu → dish → cart → kitchen → live tracking → card payment), runs axe on every screen, places an order with the keyboard alone, checks what a screen reader is told about prices and order states, honours reduced motion, and reads the menu offline. Paying by card needs the API to hold Stripe test keys and Stripe's webhooks forwarded to it (`stripe listen --forward-to localhost:5143/api/v1/payments/webhook`); without them those tests report as skipped. CI runs the suite in the `PWA E2E (Playwright)` job, with the keys from the `STRIPE_TEST_SECRET_KEY` and `STRIPE_TEST_PUBLISHABLE_KEY` repository secrets. Lighthouse CI audits the menu on a mobile profile against the same API.

CI (`.github/workflows/ci.yml`) enforces a hard **≥70% line-coverage** gate on `Domain` + `Application` only (`coverlet.runsettings` + ReportGenerator), on every push to any branch, which is also what pull requests are checked against. I haven't connected an external coverage service (Codecov/Coveralls), so that gate is the only coverage figure I report.

## Deployment

**Self-hosted (single VM), the one in use.** `docker-compose.prod.yml` (root) runs Caddy, the API, the nginx-served PWA, PostgreSQL and Redis on one Docker host. Caddy is the only container that publishes ports and gets the Let's Encrypt certificates for `app.<domain>` and `api.<domain>`; everything else stays on internal networks, with memory and CPU limits. The PWA image reads the domain when it starts, so one image serves any domain.

Pushing a `v*` tag deploys it: `.github/workflows/deploy.yml` publishes both images to GHCR and asks the server's deploy gate (`infrastructure/deploy/deploy-gate.sh`) to run them. The workflow's SSH key can run nothing else, the server's host key is pinned, and the gate backs up the database, waits for `/health` through Caddy and goes back to the previous version on its own if the new one does not come up. The same tag also builds the desktop installers into a draft release (`desktop-release.yml`). A cron job on the server checks `/health` every five minutes and writes to Telegram after two failures in a row, and again when it recovers. [`docs/deployment.md`](docs/deployment.md) walks through all of it, and [`docs/runbooks/disaster-recovery.md`](docs/runbooks/disaster-recovery.md) covers backups and restores.

**Cloud (Azure).** `infrastructure/terraform/` still provisions Azure App Service, managed PostgreSQL, Redis, Key Vault, Service Bus, Static Web Apps, Storage and Monitor across `dev`/`staging`/`prod`. I removed its deploy workflows once the server took over, since they never ran; [`infrastructure/terraform/README.md`](infrastructure/terraform/README.md) says where to find them.

## Demo

The deployment runs as a public demo (`DEMO_MODE=true`): the demo restaurant is reset every night at 04:00 Madrid time, both apps say so in a banner, payments only take Stripe test cards, and `/demo` on the web app shows the QR codes of three tables with instructions for trying it from a phone. The desktop installers of each release connect to the demo as its terminal; staff sign in with PIN 1234.

## Roadmap

- **Row-Level Security across the whole API.** Anonymous QR ordering already runs as the restricted `rushorder_app` role ([`docs/product/qr-session-design.md`](docs/product/qr-session-design.md)), and the integration tests prove it. Staff login, the Dapper analytics and admin reads, background jobs, the Stripe webhook, onboarding and public reservations still read without a tenant, so the default local configuration keeps connecting as the table owner until they are moved over.
- **ML-based recommendations** ([`docs/product/recommendations-ml-plan.md`](docs/product/recommendations-ml-plan.md)) — replaces today's manually-configured SQL co-occurrence pairing rules with a trained model.

## Contributing

This is a solo-maintained portfolio project, so the repository is configured for one maintainer rather than a team.

**Branch protection on `main`** (GitHub → Settings → Branches):

| Rule | Setting | Why |
|------|---------|-----|
| Required status checks | `Backend CI (.NET)`, `PWA CI (Node)`, `Docker Build & Trivy Scan`, `Dependency Vulnerability Check`, `Lighthouse CI` | Nothing merges through a PR unless build, tests (≥70% coverage gate), lint/type-check, Lighthouse, container scan and dependency audit pass. |
| Require a pull request | Yes, **0 approvals** | GitHub doesn't let authors approve their own PRs, so a required approval would block a solo maintainer. The checks are the gate. |
| Require up-to-date branch | No | Avoids forcing a rebase of every Dependabot PR after each merge. |
| Force pushes / deletion | Blocked | Protects published history. |
| Enforce for admins | No | The maintainer can still push directly to `main`; those pushes run the same CI. |

`CODEOWNERS` assigns everything to the maintainer so PRs (including Dependabot's) are auto-requested for review; code-owner review is not required.

## License

Released under the [MIT License](LICENSE).
