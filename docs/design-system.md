# Sistema visual

Reglas y tokens vigentes del diseño de la webapp y del escritorio. Lo llamo «grafito y brasa»: superficies grafito en el escritorio, claras en la PWA, y el naranja del logo (`#E37821`) como único color de marca. Tipografía Inter para texto y JetBrains Mono para cifras, horas e identificadores.

## Reglas

1. El naranja solo marca acción o selección: botón principal, foco, elemento activo. Nunca un estado.
2. Los botones naranjas llevan texto casi negro (`#1A1206`). El blanco sobre `#E37821` no llega al contraste mínimo.
3. Cada estado tiene un color y siempre va con su nombre: nadie depende solo del color para leerlo.
4. Cifras, horas e importes en JetBrains Mono con números tabulares para que no bailen al actualizarse.
5. Cada rol ve solo su menú: encargado, sala o cocina. Cocina trabaja a pantalla completa, sin barra lateral.
6. Si un dato no llega, el widget lo dice y ofrece reintentar. Nunca se rellena con datos de ejemplo.

Además: objetivo táctil mínimo de 44 px (`touch.min`) y 56 px en cocina y en la llamada a la acción principal (`touch.large`).

## Tokens

La única fuente es [`design/tokens.json`](../design/tokens.json) (formato DTCG). No escribo colores a mano en ningún otro sitio.

| Grupo | Qué contiene | Dónde se usa |
| --- | --- | --- |
| `brand` | `ember` y sus variantes: texto sobre ember, ember como texto sobre claro u oscuro, fondos suaves | PWA y escritorio |
| `dark` | superficies, bordes y textos del tema oscuro | escritorio |
| `light` | superficies, bordes y textos del tema claro | PWA |
| `state` | estados de pedido y mesa, `fg`/`bg` sobre oscuro; `free` y `bill-requested` son alias | escritorio |
| `tag` | etiquetas del menú (vegano, popular, sin gluten, alérgeno) sobre claro | PWA |
| `type` | familias, pesos, tamaños (12–72), tracking e interlineado | ambos |
| `space` | escala de 4 px; la clave es el múltiplo de 4 | ambos |
| `radius` | `sm` 6 · `md` 10 · `lg` 12 · `xl` 14 · `2xl` 16 · `pill` 999 | ambos |
| `touch` | `min` 44 · `large` 56 | ambos |

Los valores concretos están en los archivos generados, que son legibles:

- [`pwa/src/shared/styles/tokens.css`](../pwa/src/shared/styles/tokens.css): variables CSS (`--brand-ember`, `--light-text`, `--state-new-fg`…).
- [`pwa/src/shared/styles/tokens.theme.css`](../pwa/src/shared/styles/tokens.theme.css): bloque `@theme inline` de Tailwind 4 que apunta a esas variables. Las clases quedan como `bg-ember text-on-ember`, `text-light-text`, `bg-state-new-bg`, `rounded-xl`, `min-h-touch`.
- [`pwa/src/shared/styles/tokens.values.ts`](../pwa/src/shared/styles/tokens.values.ts): `colorValues` con los hex resueltos, para Stripe Elements y el canvas del confeti, que no leen variables CSS.
- [`desktop/src/RushOrder.Desktop.Avalonia/Styles/Tokens.axaml`](../desktop/src/RushOrder.Desktop.Avalonia/Styles/Tokens.axaml): `Color` + `SolidColorBrush` por color (`BrandEmberBrush`, `DarkSurfaceBrush`, `StateLateFgBrush`…), `FontSans`/`FontMono`, `FontSizeN`, `SpaceN` (double) y `SpaceThicknessN` (Thickness), `RadiusMd`…, `TouchMin`/`TouchLarge`.

`pwa/public/offline.html` se sirve sin el bundle, así que copia a mano los cinco valores que usa, con los mismos nombres de variable.

## Regenerar

```bash
cd design
npm ci
npm run tokens   # tokens.json -> los cuatro archivos de arriba
npm run brand    # design/brand/logo.svg -> favicon, iconos del manifest, apple-touch-icon, logo y app.ico del escritorio
```

Los archivos generados llevan la cabecera «generated from design/tokens.json, do not edit». El job de PWA en CI ejecuta `npm run tokens` y falla si algo cambia, así que un cambio en `tokens.json` va siempre con sus generados en el mismo commit.

Los iconos no se comprueban en CI: el PNG que produce sharp puede variar entre versiones. Los regenero cuando cambia el logo y los subo.

## Logo y fuentes

- `design/brand/logo.svg` está vectorizado a partir del PNG original de 256 px: círculo ember y la R en blanco. El icono maskable y el de Apple rellenan el cuadrado de ember y reducen el logo al 80 % para que la R quede dentro de la zona segura.
- La PWA sirve Inter (400–700) y JetBrains Mono (500–700) desde el propio bundle con `@fontsource`, solo el subconjunto latino.
- El escritorio embebe los TTF en `Assets/Fonts`, junto a sus licencias OFL.
