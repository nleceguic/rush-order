# Rush Order — local working rules

This file is local. It is listed in `.git/info/exclude` and must never be committed.

## What this repo is

Multi-tenant restaurant ordering system:

- `backend/` — ASP.NET Core API, Clean Architecture (Domain / Application / Infrastructure / API), CQRS with MediatR, EF Core for writes, Dapper for analytics reads, PostgreSQL with Row-Level Security, Redis, SignalR (`RestaurantHub`, `OrderTrackingHub`).
- `pwa/` — customer web app. React + Vite + TypeScript (strict), Tailwind, TanStack Query, Zustand, i18next, vite-plugin-pwa, Playwright.
- `desktop/` — staff app. `RushOrder.Desktop.Avalonia` is the app going forward. `RushOrder.Desktop` (WinForms) is legacy: read it to port behaviour, never extend it. It is deleted in P25.
- `infrastructure/` — docker compose for local dev, Terraform for Azure (optional path, not the main deployment).

## Commands

```bash
# local infrastructure (Postgres, Redis, pgAdmin, MailHog)
bash infrastructure/docker/start-dev.sh

# backend
dotnet build rush-order.sln -c Release
dotnet test rush-order.sln -c Release --filter "FullyQualifiedName!~IntegrationTests"
dotnet test rush-order.sln -c Release            # full suite, needs Docker running

# pwa
cd pwa && npm ci && npm run lint && npm run type-check && npm run test:ci && npm run build
cd pwa && npm run test:e2e

# desktop
dotnet run --project desktop/src/RushOrder.Desktop.Avalonia
```

The developer works on Windows 11 with Docker Desktop. Prefer commands that work in PowerShell and Git Bash alike.

## Git rules

- One branch per task, named after the task (`p07-design-tokens`). Branch from an up-to-date `main`.
- Small commits, Conventional Commits in English (`feat(pwa): …`, `fix(api): …`, `refactor(desktop): …`, `test: …`, `docs: …`, `chore: …`).
- Never add AI attribution of any kind: no `Co-Authored-By`, no "Generated with", no mention of Claude or AI in commits, code, comments, docs or PR text.
- Push the task branch, open a PR and squash-merge it once every required CI check passes. Never rewrite `main`.
- Never commit `.plan/`, `CLAUDE.md`, `.env*` with real values, keys or certificates.

## Code and docs hygiene

- Comments explain why, in English, and never reference prompts, tasks, plans or phases ("Task 7", "P12", "as per the plan").
- Docs read as written by the developer, first person singular where a voice is needed. No filler, no "this section explains…", no emoji headings.
- No dead code, no commented-out blocks, no TODOs without an issue reference.
- Never hide a failure behind sample data. When data cannot load, the UI shows an error or offline state with a retry.

## Design source of truth

- Visual reference: `.plan/mockups/*.dc.html`. They are HTML mockups with inline styles; read them for layout, spacing, copy, colours and states. They are not runnable and must not be copied into the repo.
  - Desktop: `Login`, `Sidebar`, `Main` (Inicio), `Tables`, `Orders`, `Kitchen`, `Tokens` (visual system).
  - Customer web app: `PwaLanding`, `PwaMenu`, `PwaProduct`, `PwaCart`, `PwaTracking`, `PwaPay`.
- After P07, `design/tokens.json` is the single source for colours, type, spacing and radii. Never hard-code a colour that is not a token.
- Brand colour is ember `#E37821` taken from the logo. Text on ember is `#1A1206`, never white.
- Minimum touch target 44 px; kitchen buttons and main calls to action 56 px.
- Every order or table state is shown with its dot and its label, never colour alone.
- UI copy is Spanish. The PWA keeps every string in i18next (`es`, `ca`, `en`, `fr`); the desktop app uses Spanish only for v1.0.

## Working method

1. Read the code involved before changing it. If the task description and the code disagree, or a required piece does not exist, stop and explain instead of guessing.
2. Keep changes inside the scope of the task. Note anything else you find in the final report.
3. Before reporting done: build, run the relevant tests, and for UI work run the app and check the screen against the mockup.
4. Final report: what changed, what was verified and how, what was not verified, open questions.
