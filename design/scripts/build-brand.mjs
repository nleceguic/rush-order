// Renders every app icon from design/brand/logo.svg.
//
// The logo is a full-bleed ember circle, so the maskable and Apple icons fill the
// square with ember and scale the circle down to 80 %: the glyph then sits inside
// the maskable safe zone and the circle edge disappears into the background.
import { copyFile, mkdir, readFile, writeFile } from 'node:fs/promises';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import sharp from 'sharp';

const here = dirname(fileURLToPath(import.meta.url));
const root = resolve(here, '../..');
const logo = resolve(root, 'design/brand/logo.svg');
const tokens = JSON.parse(await readFile(resolve(root, 'design/tokens.json'), 'utf8'));
const ember = tokens.brand.ember.$value;

const pwa = (p) => resolve(root, 'pwa/public', p);
const desktop = (p) => resolve(root, 'desktop/src/RushOrder.Desktop.Avalonia/Assets', p);

const svg = await readFile(logo);

async function render(size) {
  return sharp(svg, { density: Math.max(72, Math.ceil((72 * size) / 256) * 2) })
    .resize(size, size)
    .png({ compressionLevel: 9 })
    .toBuffer();
}

async function renderOnEmber(size, scale = 0.8) {
  const inner = Math.round(size * scale);
  const offset = Math.round((size - inner) / 2);
  return sharp({ create: { width: size, height: size, channels: 4, background: ember } })
    .composite([{ input: await render(inner), left: offset, top: offset }])
    .flatten({ background: ember })
    .png({ compressionLevel: 9 })
    .toBuffer();
}

// ICO with PNG-compressed entries, which every Windows version since Vista reads.
function ico(images) {
  const header = Buffer.alloc(6 + 16 * images.length);
  header.writeUInt16LE(0, 0);
  header.writeUInt16LE(1, 2);
  header.writeUInt16LE(images.length, 4);
  let offset = header.length;
  images.forEach(({ size, png }, i) => {
    const entry = 6 + 16 * i;
    header.writeUInt8(size >= 256 ? 0 : size, entry);
    header.writeUInt8(size >= 256 ? 0 : size, entry + 1);
    header.writeUInt8(0, entry + 2);
    header.writeUInt8(0, entry + 3);
    header.writeUInt16LE(1, entry + 4);
    header.writeUInt16LE(32, entry + 6);
    header.writeUInt32LE(png.length, entry + 8);
    header.writeUInt32LE(offset, entry + 12);
    offset += png.length;
  });
  return Buffer.concat([header, ...images.map((i) => i.png)]);
}

async function icoOf(sizes) {
  return ico(await Promise.all(sizes.map(async (size) => ({ size, png: await render(size) }))));
}

async function write(path, data) {
  await mkdir(dirname(path), { recursive: true });
  await writeFile(path, data);
  console.log(`✔︎ ${path.slice(root.length + 1)}`);
}

await mkdir(pwa('icons'), { recursive: true });
await copyFile(logo, pwa('favicon.svg'));
console.log('✔︎ pwa/public/favicon.svg');
await write(pwa('favicon.ico'), await icoOf([16, 32, 48]));
await write(pwa('apple-touch-icon.png'), await renderOnEmber(180));
await write(pwa('icons/icon-192.png'), await render(192));
await write(pwa('icons/icon-512.png'), await render(512));
await write(pwa('icons/icon-512-maskable.png'), await renderOnEmber(512));

await write(desktop('logo-256.png'), await render(256));
await write(desktop('logo-512.png'), await render(512));
await write(desktop('app.ico'), await icoOf([16, 24, 32, 48, 64, 128, 256]));
