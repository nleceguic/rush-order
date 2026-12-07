# Baseline — 2026-12-06

Estado de partida del repo antes de empezar las tareas. Rama `p00-setup` creada desde `main` @ `7910649`. Sin cambios de código.

## Toolchain

| Herramienta | Instalado | Esperado |
|---|---|---|
| .NET SDK | 8.0.428, **por usuario** en `%USERPROFILE%\.dotnet` (sin admin) | `global.json`: `8.0.100`, `rollForward: latestFeature`, sin prerelease |
| .NET runtimes (máquina) | `Microsoft.NETCore.App 8.0.22`, `Microsoft.WindowsDesktop.App 8.0.22` en `C:\Program Files\dotnet` | — |
| Node | v24.11.1 (npm 11.6.2) | — |
| Docker | Docker Desktop, engine 29.1.2 | — |

Al empezar no había ningún SDK instalado (solo los runtimes). El instalador de máquina (`winget install Microsoft.DotNet.SDK.8`) quedó bloqueado esperando UAC, así que lo cancelé e instalé el SDK con `dotnet-install.ps1 -Channel 8.0 -InstallDir %USERPROFILE%\.dotnet -NoPath`.

**Importante:** el `dotnet.exe` de `C:\Program Files\dotnet` va primero en el PATH y no ve ese SDK. Para usarlo:

```bash
# Git Bash
export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$PATH"
```
```powershell
# PowerShell
$env:DOTNET_ROOT="$env:USERPROFILE\.dotnet"; $env:PATH="$env:USERPROFILE\.dotnet;$env:PATH"
```

Solución definitiva (con admin): `winget install Microsoft.DotNet.SDK.8`, que lo deja en Program Files.

## Backend

### `dotnet build rush-order.sln -c Release`

OK — 0 errores, 21 advertencias. Las únicas:

| Código | Dónde | Detalle |
|---|---|---|
| NU1903 | `RushOrder.Infrastructure` | `Microsoft.AspNetCore.SignalR.StackExchangeRedis` 8.0.31 tiene una vulnerabilidad **alta** conocida |
| NU1701 | `RushOrder.Desktop` (WinForms) y sus tests | `OpenTK 3.1.0`, `OpenTK.GLControl 3.1.0` y `SkiaSharp.Views.WindowsForms 3.119.0` restaurados contra .NET Framework |
| CS8604 | `backend/src/RushOrder.Infrastructure/Services/SmtpNotificationService.cs:197` | posible null en `password` de `AuthenticateAsync` |
| CS0108 | `desktop/src/RushOrder.Desktop.Avalonia/Controls/KpiCardBase.axaml.cs:21,28` | `ContentProperty` y `Content` ocultan los de `ContentControl` |
| CS9124 | `desktop/src/RushOrder.Desktop.Avalonia/ViewModels/Dashboard/AlertRowViewModel.cs:7` | parámetro del constructor primario capturado y también usado para inicializar un miembro |
| CS0162 | `desktop/src/RushOrder.Desktop/Program.cs:120` | código inaccesible (legacy) |
| CS8602 | `desktop/src/RushOrder.Desktop/Views/Menu/MenuManagementControl.cs:416` | posible desreferencia nula (legacy) |
| CS0414 | `desktop/src/RushOrder.Desktop/Views/Orders/KanbanColumn.cs:19` | `_dragOver` asignado y nunca leído (legacy) |

### Tests sin integración

`dotnet test rush-order.sln -c Release --filter "FullyQualifiedName!~IntegrationTests"`: **128 pasan, 0 fallan, 0 omitidos.**

| Proyecto | Tests |
|---|---|
| RushOrder.Domain.Tests | 47 |
| RushOrder.Application.Tests | 49 |
| RushOrder.Desktop.Tests | 5 |
| RushOrder.Desktop.Avalonia.Tests | 27 |

### Tests de integración

`RushOrder.API.IntegrationTests` con Docker en marcha: **40 pasan, 0 fallan** (≈2 min).

Total de la solución: 168 tests, todos en verde.

## PWA (`pwa/`)

| Paso | Resultado |
|---|---|
| `npm ci` | OK. `npm audit`: 50 vulnerabilidades (3 low, 23 moderate, 19 high, 5 critical) |
| `npm run lint` | OK, 0 avisos (`--max-warnings 0`) |
| `npm run type-check` | OK |
| `npm run test:ci` | OK pero **no hay tests unitarios**: "No test files found" (pasa por `--passWithNoTests`). Solo existe `pwa/tests/e2e` (Playwright, no ejecutado) |
| `npm run build` | OK, sin avisos. PWA v0.21.2, generateSW, precache 40 entradas (856 KiB) |

## Desktop (`desktop/`)

Todos `net8.0-windows` y **todos compilan** en esta máquina (dentro del build de la solución):

- `src/RushOrder.Desktop` (WinForms, legacy)
- `src/RushOrder.Desktop.Core`
- `src/RushOrder.Desktop.Avalonia`
- `tests/RushOrder.Desktop.Tests`
- `tests/RushOrder.Desktop.Avalonia.Tests`

No he arrancado la app.

## Ramas y "master"

- Rama por defecto: `main` (local y `origin/HEAD -> origin/main`).
- Workflows: sin referencias a `master`. `ci.yml` corre en push a `**` y PR a `main`.
- Referencias a `master` que quedan en docs:
  - `README.md:305` — "development currently happens directly on `master`…"
  - `README.md:322` — "**Branch protection on `master`**"
  - `README.md:330` — "push directly to `master`"
  - `docs/superpowers/plans/2026-09-05-tables-floorplan-avalonia-implementation.md:11` — "merged to `master` at `428bfb6`" (histórico, probablemente correcto tal cual)
