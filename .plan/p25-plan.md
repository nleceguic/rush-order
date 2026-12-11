# P25 · Instalador, adiós WinForms y CI — plan

Ejecución en esta sesión, sin subagentes. Test primero; commits pequeños en inglés.

1. Actualizaciones. `Updates/`: `IAppUpdater` (Velopack detrás), `UpdateService` (hosted: comprueba y descarga al arrancar). `ShellViewModel.EndShift`: con una versión lista, en cierre manual o por inactividad, revoca la sesión (2 s como mucho), comprueba que nadie ha entrado y reinicia. Sesión caducada no: alguien está trabajando. `SetAutoApplyOnStartup(false)`.
   - packId `RushOrderDesktop`: no puede ser `RushOrder`, porque Velopack instala en %LOCALAPPDATA%\{packId} y ahí están los datos.
2. Metadatos en el csproj (Product, Company, Authors, Version) e icono existente de P07.
3. `desktop/pack.sh VERSION [DIR]` + vpk fijado en `.config/dotnet-tools.json`.
4. Borrar WinForms: proyectos, solución, paquetes sin uso, `EnableWindowsTargeting`, comentarios.
5. CI: matriz windows/ubuntu; `desktop-release.yml` en tags v* → borrador.
6. README y GUIA_DE_PRUEBAS.
7. Verificación: instalar de verdad con carpeta de datos aparte, emparejar con API propia, actualizar desde un feed local al cerrar turno; AppImage en Linux (Docker/WSL). Publicar una release de prueba: lo decide el usuario.
