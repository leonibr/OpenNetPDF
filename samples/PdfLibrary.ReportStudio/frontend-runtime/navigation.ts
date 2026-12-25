import {masterGeometry} from './page-layout.js';

import type {LayerVisibility, Link, Placement, SceneLayer, ScenePage} from './scene-model.js';

const idPattern = /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;
export const validPageId = (id: unknown): id is string => typeof id === 'string' && idPattern.test(id);

export function validLink(link: Link | undefined) {
  return link && [link.x, link.y, link.width, link.height].every(value => Number.isFinite(value) && Math.abs(value) <= 10000)
    && link.width > 0 && link.height > 0 && (link.target == null || validPageId(link.target));
}

export function pageBookmarks(pages: ScenePage[]) {
  const bookmarks = [];
  let previousLevel = 0;
  for (const [index, page] of pages.entries()) {
    if (!page.bookmark) continue;
    const level = Math.min(page.bookmark, previousLevel + 1);
    bookmarks.push({index, level, title: bookmarkTitle(page, index)});
    previousLevel = level;
  }
  return bookmarks;
}

export function bookmarkTitle(page: ScenePage, index: number) {
  return page.name.replace(/[\x00-\x1f\x7f-\x9f]/g, '').trim().slice(0, 120).replace(/[\ud800-\udbff]$/, '') || 'Page ' + (index + 1);
}

export function itemMatrix(item: Placement) {
  const matrix = new DOMMatrix().translate(item.x, item.y).rotate(item.rotation).scale(item.scaleX, item.scaleY);
  return item.basis ? matrix.multiply(new DOMMatrix(item.basis)) : matrix;
}

export function pageLinkAreas(page: ScenePage, master?: ScenePage, graphics: ScenePage[] = [],
  hidden: LayerVisibility = item => item.hidden, contentsLinks?: Map<SceneLayer, Link[]>) {
  const areas: Link[] = [];
  const trim = {x: 0, y: 0, width: page.width, height: page.height};
  function visit(items: SceneLayer[], parent: DOMMatrix, clip: {x: number; y: number; width: number; height: number}) {
    for (const item of items) {
      if (hidden(item)) continue;
      const matrix = parent.multiply(itemMatrix(item));
      for (const {x, y, width, height, target} of item.link ? [item.link] : contentsLinks?.get(item) ?? []) {
        const corners = [[x,y], [x+width,y], [x,y+height], [x+width,y+height]]
          .map(([u,v]) => new DOMPoint(u, v).matrixTransform(matrix));
        const left = Math.max(clip.x, Math.min(...corners.map(point => point.x)));
        const top = Math.max(clip.y, Math.min(...corners.map(point => point.y)));
        const right = Math.min(clip.x + clip.width, Math.max(...corners.map(point => point.x)));
        const bottom = Math.min(clip.y + clip.height, Math.max(...corners.map(point => point.y)));
        if (right > left && bottom > top)
          areas.push({x: left, y: top, width: right - left, height: bottom - top, target});
      }
      const graphic = item.graphicId && graphics.find(candidate => candidate.id === item.graphicId);
      if (graphic) visit(graphic.items, matrix, clip);
      if (item.children?.length) visit(item.children, matrix, clip);
    }
  }

  function inherited(under: boolean) {
    if (!master) return;
    const {x, y, width, height, scale} = masterGeometry(page, master);
    visit(master.items.filter(item => (item.masterLayer === 'under') === under),
      new DOMMatrix().translate(x, y).scale(scale), {x, y, width, height});
  }

  inherited(true);
  visit(page.items, new DOMMatrix(), trim);
  inherited(false);
  return areas;
}

export function retargetPageLinks(items: SceneLayer[], from: string, to: string | null) {
  for (const item of items) {
    if (item.link?.target === from) item.link.target = to;
    if (item.children?.length) retargetPageLinks(item.children, from, to);
  }
}
