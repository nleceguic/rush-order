// Builds the platform files from design/tokens.json:
//   pwa/src/shared/styles/tokens.css              CSS custom properties
//   pwa/src/shared/styles/tokens.theme.css        Tailwind 4 theme pointing at those properties
//   pwa/src/shared/styles/tokens.values.ts         resolved colours for non-CSS consumers
//   desktop/src/RushOrder.Desktop.Avalonia/Styles/Tokens.axaml
import StyleDictionary from 'style-dictionary';

const HEADER = 'generated from design/tokens.json, do not edit';
const AVALONIA_ASSEMBLY = 'RushOrder.Desktop.Avalonia';

const pascal = (parts) =>
  parts
    .flatMap((p) => String(p).split('-'))
    .map((p) => p.charAt(0).toUpperCase() + p.slice(1))
    .join('');

const cssVar = (token) => `var(--${token.name})`;
const px = (value) => Number.parseFloat(String(value));
const groupOf = (token) => token.path[0];

StyleDictionary.registerFileHeader({
  name: 'rush/header',
  fileHeader: () => [HEADER],
});

// Brand colours drop their group name so the classes read as bg-ember and text-on-ember;
// every other colour keeps it (bg-dark-surface, text-state-new-fg).
const tailwindColorKey = (token) =>
  (groupOf(token) === 'brand' ? token.path.slice(1) : token.path).join('-');

// Tailwind 4 theme namespace for a token, or undefined when Tailwind has no use for it.
const tailwindThemeVar = (token) => {
  const [group, sub, key] = token.path;
  if (token.$type === 'color') return `--color-${tailwindColorKey(token)}`;
  if (group === 'type' && sub === 'family') return `--font-${key}`;
  if (group === 'type' && sub === 'size') return `--text-${key}`;
  if (group === 'type' && sub === 'tracking') return `--tracking-${key}`;
  if (group === 'type' && sub === 'line-height') return `--leading-${key}`;
  if (group === 'space') return `--spacing-${sub}`;
  if (group === 'radius') return `--radius-${sub}`;
  // Touch targets live in the spacing scale so min-h-touch, w-touch-large and friends exist.
  if (group === 'touch') return sub === 'min' ? '--spacing-touch' : `--spacing-touch-${sub}`;
  return undefined;
};

// `inline` makes every utility read the token variable itself (rounded-md becomes
// border-radius: var(--radius-md)) and `reference` keeps Tailwind from emitting the theme
// variables, so tokens.css stays the only place they are declared. Without it the radius
// tokens, which share Tailwind's --radius-* names, would be redeclared as var(--radius-*).
StyleDictionary.registerFormat({
  name: 'rush/tailwind-theme',
  format: ({ dictionary }) => {
    const lines = [];
    for (const token of dictionary.allTokens) {
      const themeVar = tailwindThemeVar(token);
      if (themeVar !== undefined) lines.push(`  ${themeVar}: ${cssVar(token)};`);
    }
    return [`/* ${HEADER} */`, '', '@theme inline reference {', ...lines, '}', ''].join('\n');
  },
});

StyleDictionary.registerFormat({
  name: 'rush/color-values',
  format: ({ dictionary }) => {
    const values = {};
    for (const token of dictionary.allTokens.filter((t) => t.$type === 'color')) {
      values[tailwindColorKey(token)] = token.$value;
    }
    const literal = JSON.stringify(values, null, 2).replace(/"([A-Za-z_][A-Za-z0-9_]*)":/g, '$1:');
    return [
      `// ${HEADER}`,
      '',
      '// Resolved colours for code that cannot read CSS custom properties,',
      '// such as the Stripe Elements iframe or a canvas.',
      `export const colorValues = ${literal} as const`,
      '',
    ].join('\n');
  },
});

const xml = (s) => String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

StyleDictionary.registerFormat({
  name: 'rush/avalonia',
  format: ({ dictionary }) => {
    const lines = [];
    const section = (title) => lines.push('', `  <!-- ${title} -->`);
    const byGroup = (...groups) => dictionary.allTokens.filter((t) => groups.includes(groupOf(t)));

    section('Colours');
    for (const token of dictionary.allTokens.filter((t) => t.$type === 'color')) {
      const name = pascal(token.path);
      lines.push(`  <Color x:Key="${name}Color">${token.$value}</Color>`);
      lines.push(`  <SolidColorBrush x:Key="${name}Brush" Color="${token.$value}" />`);
    }

    section('Type');
    for (const token of byGroup('type')) {
      const [, sub, key] = token.path;
      if (sub === 'family') {
        const family = token.original.$value[0];
        lines.push(
          `  <FontFamily x:Key="Font${pascal([key])}">avares://${AVALONIA_ASSEMBLY}/Assets/Fonts#${xml(family)}</FontFamily>`,
        );
      } else if (sub === 'size') {
        lines.push(`  <x:Double x:Key="FontSize${key}">${px(token.$value)}</x:Double>`);
      }
    }

    // Margin and Padding are Thickness-typed: a boxed double from a StaticResource does not
    // convert to Thickness, so every spacing step exists in both forms.
    section('Spacing, 4 px scale. SpaceN is N × 4 px.');
    for (const token of byGroup('space')) {
      lines.push(`  <x:Double x:Key="Space${token.path[1]}">${px(token.$value)}</x:Double>`);
    }
    for (const token of byGroup('space')) {
      lines.push(`  <Thickness x:Key="SpaceThickness${token.path[1]}">${px(token.$value)}</Thickness>`);
    }

    section('Radii');
    for (const token of byGroup('radius')) {
      lines.push(`  <CornerRadius x:Key="Radius${pascal([token.path[1]])}">${px(token.$value)}</CornerRadius>`);
    }

    section('Touch targets');
    for (const token of byGroup('touch')) {
      lines.push(`  <x:Double x:Key="Touch${pascal([token.path[1]])}">${px(token.$value)}</x:Double>`);
    }

    return [
      `<!-- ${HEADER} -->`,
      '<ResourceDictionary xmlns="https://github.com/avaloniaui"',
      '                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">',
      ...lines,
      '',
      '</ResourceDictionary>',
      '',
    ].join('\n');
  },
});

const sd = new StyleDictionary({
  source: ['tokens.json'],
  usesDtcg: true,
  log: { verbosity: 'default', warnings: 'error' },
  platforms: {
    css: {
      transforms: ['attribute/cti', 'name/kebab', 'fontFamily/css'],
      buildPath: '../pwa/src/shared/styles/',
      files: [
        {
          destination: 'tokens.css',
          format: 'css/variables',
          options: { fileHeader: 'rush/header', outputReferences: true },
        },
      ],
    },
    tailwind: {
      transforms: ['attribute/cti', 'name/kebab'],
      buildPath: '../pwa/src/shared/styles/',
      files: [
        { destination: 'tokens.theme.css', format: 'rush/tailwind-theme' },
        { destination: 'tokens.values.ts', format: 'rush/color-values' },
      ],
    },
    avalonia: {
      transforms: ['attribute/cti', 'name/pascal'],
      buildPath: `../desktop/src/${AVALONIA_ASSEMBLY}/Styles/`,
      files: [{ destination: 'Tokens.axaml', format: 'rush/avalonia' }],
    },
  },
});

await sd.buildAllPlatforms();
