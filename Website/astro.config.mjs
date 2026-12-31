// SPDX-License-Identifier: AGPL-3.0-or-later

import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { basename } from 'node:path';
import { fileURLToPath } from 'node:url';
import { satteri } from '@astrojs/markdown-satteri';
import starlight from '@astrojs/starlight';
import { defineConfig } from 'astro/config';

// Own domain later: put it into `site`, and make `base` '/'. See Docs/website.md.
const site = 'https://skellyvamps.github.io';
const base = '/GraveShift';

const repository = 'https://github.com/SkellyVamps/GraveShift';
const docs = fileURLToPath(new URL('./src/content/docs/', import.meta.url));
const generatedSidebar = fileURLToPath(new URL('./src/generated/sidebar.json', import.meta.url));

/**
 * The pages of a folder: first the ones in `order`, then all others by name. So a new page shows up in the sidebar by itself.
 * Pages that don't exist (yet), drafts and pages that ask to stay hidden are left out.
 */
function pagesIn(folder, order) {
  const path = `${docs}${folder}`;
  if (!existsSync(path)) return [];

  const names = readdirSync(path)
    .filter((file) => /\.mdx?$/.test(file) && !['index', '404'].includes(basename(file).replace(/\.mdx?$/, '')))
    .filter((file) => {
      const [, frontmatter = ''] = readFileSync(`${path}${file}`, 'utf8').split(/^---\s*$/m);
      return !/^draft:\s*true/m.test(frontmatter) && !/^\s+hidden:\s*true/m.test(frontmatter);
    })
    .map((file) => file.replace(/\.mdx?$/, ''));

  const place = (name) => (order.includes(name) ? order.indexOf(name) : order.length);
  return names.sort((a, b) => place(a) - place(b) || a.localeCompare(b)).map((name) => ({ slug: `${folder}${name}`.toLowerCase() }));
}

const startHere = pagesIn('', [
  'join',
  'first-shift',
  'voice-chat',
  'roleplay',
  'features',
  'standing',
  'skills',
  'discord',
  'contribute',
]);
const reference = pagesIn('reference/', ['jobs', 'game-modes', 'changelog', 'credits']);

// Written by tools/build_content.py. Without it the site still starts, only without the guidebook.
const guidebook = existsSync(generatedSidebar) ? JSON.parse(readFileSync(generatedSidebar, 'utf8')) : [];

const sidebar = [
  { label: 'Start here', items: startHere },
  { label: 'Reference', items: reference },
  { label: 'Guidebook', items: guidebook },
].filter((group) => group.items.length > 0);

// Wide tables scroll sideways on phones. Who uses a keyboard can only do that if they can get to the table.
const reachableTables = {
  name: 'reachable-tables',
  element: { filter: ['table'], visit: (node, context) => context.setProperty(node, 'tabIndex', 0) },
};

export default defineConfig({
  site,
  base,
  trailingSlash: 'always',
  markdown: { processor: satteri({ hastPlugins: [reachableTables] }) },
  integrations: [
    starlight({
      title: 'The Grave Yard Shift',
      description:
        'Website and wiki of The Grave Yard Shift, a Space Station 14 server with voice chat: how to join, how to play and the whole guidebook.',
      favicon: '/favicon.svg',
      social: [
        { icon: 'discord', label: 'Discord', href: 'https://discord.gg/G83hjqjx3x' },
        { icon: 'github', label: 'Source code on GitHub', href: repository },
      ],
      editLink: { baseUrl: `${repository}/edit/master/Website/` },
      sidebar,
      routeMiddleware: './src/route-data.ts',
      customCss: [
        '@fontsource-variable/big-shoulders/wght.css',
        '@fontsource-variable/atkinson-hyperlegible-next/wght.css',
        '@fontsource-variable/atkinson-hyperlegible-next/wght-italic.css',
        './src/styles/theme.css',
        './src/styles/guidebook.css',
      ],
      components: {
        Footer: './src/components/Footer.astro',
        Hero: './src/components/Hero.astro',
        SiteTitle: './src/components/SiteTitle.astro',
        ThemeProvider: './src/components/ThemeProvider.astro',
      },
      head: [
        { tag: 'link', attrs: { rel: 'icon', type: 'image/png', sizes: '48x48', href: `${base}/favicon-48.png` } },
        { tag: 'link', attrs: { rel: 'apple-touch-icon', href: `${base}/apple-touch-icon.png` } },
        { tag: 'meta', attrs: { name: 'theme-color', content: '#0b1426' } },
        { tag: 'meta', attrs: { property: 'og:image', content: `${site}${base}/social.png` } },
        { tag: 'meta', attrs: { property: 'og:image:width', content: '1200' } },
        { tag: 'meta', attrs: { property: 'og:image:height', content: '630' } },
        { tag: 'meta', attrs: { property: 'og:image:alt', content: 'The Grave Yard Shift. The Y is a lighthouse. Keep the lights on.' } },
      ],
    }),
  ],
});
