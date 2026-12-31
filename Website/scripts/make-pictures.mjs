// SPDX-License-Identifier: AGPL-3.0-or-later

// Makes the site's icons and the picture that Discord and others show with a link, from our own logo in Resources/Textures/Logo.
// Only needed after the logo has changed: node scripts/make-pictures.mjs

import { readFileSync } from 'node:fs';
import { copyFile } from 'node:fs/promises';
import sharp from 'sharp';

const logos = new URL('../../Resources/Textures/Logo/', import.meta.url);
const out = new URL('../public/', import.meta.url);
const icon = new URL('icon/icon.svg', logos);

await copyFile(icon, new URL('favicon.svg', out));
await copyFile(new URL('icon/icon-48x48.png', logos), new URL('favicon-48.png', out));

// Phones round the corners themselves.
await sharp(readFileSync(icon), { density: 72 * (180 / 64) })
  .flatten({ background: '#0b1426' })
  .png({ compressionLevel: 9 })
  .toFile(new URL('apple-touch-icon.png', out).pathname);

let seed = 14;
const random = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
const stars = Array.from({ length: 70 }, () => {
  const [x, y, light] = [random() * 1200, random() * 500, 0.15 + random() * 0.45];
  return `<rect x="${x.toFixed()}" y="${y.toFixed()}" width="3" height="3" fill="#c9ced6" opacity="${light.toFixed(2)}"/>`;
}).join('');

const scene = `<svg xmlns="http://www.w3.org/2000/svg" width="1200" height="630">
<rect width="1200" height="630" fill="#0b1426"/>${stars}
<path fill="#15233d" d="M0,630V568H260V552H330V568H610L630,544H760V520H770V544H930L952,568H1200V630Z"/>
<path fill="#26334c" d="M0,630V592H180L198,576H420L438,592H760L772,582H1020L1032,592H1200V630Z"/>
<path fill="#f2a33a" d="M230,582h14v4h-14zM256,582h14v4h-14zM812,588h14v4h-14zM838,588h14v4h-14z"/></svg>`;

// The logo sits at the very top, so that its beams leave the picture instead of being cut off inside it.
const logo = await sharp(new URL('logo.svg', logos).pathname, { density: 72 * (1120 / 780) }).resize({ width: 1120 }).png().toBuffer();
await sharp(Buffer.from(scene))
  .composite([{ input: logo, left: 40, top: 0 }])
  .png({ compressionLevel: 9, palette: true, quality: 90 })
  .toFile(new URL('social.png', out).pathname);
