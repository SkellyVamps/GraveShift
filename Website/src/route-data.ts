// SPDX-License-Identifier: AGPL-3.0-or-later

import { getCollection } from 'astro:content';
import { defineRouteMiddleware } from '@astrojs/starlight/route-data';

const base = import.meta.env.BASE_URL.replace(/\/$/, '');
let titles: Map<string, string> | undefined;

// "Previous" and "Next" take their names from the sidebar, where the first page of every guidebook chapter is just "Overview".
// Show the title of the page instead.
export const onRequest = defineRouteMiddleware(async (context) => {
  titles ??= new Map((await getCollection('docs')).map(({ id, data }) => [`${base}/${id}/`, data.title]));

  const { pagination } = context.locals.starlightRoute;
  for (const link of [pagination.prev, pagination.next]) {
    if (link?.label === 'Overview') link.label = titles.get(link.href) ?? link.label;
  }
});
