import {printableGlyph} from './report-text.js';
import {pageBookmarks} from './navigation.js';
import type {PageContext, PageField, ScenePage} from './scene-model.js';

export const pageFieldKinds = [
  ['number', 'Page number'], ['folio', 'Page number of last'], ['count', 'Page count'],
  ['title', 'Document title'], ['page-name', 'Page name'], ['chapter-title', 'Running chapter title'],
  ['section-title', 'Running section title'], ['section-folio', 'Page within section']
] as const;

export function pageContext(scene: {title: string; firstPageNumber?: number; pages: ScenePage[]}, index: number): PageContext {
  const first = scene.firstPageNumber ?? 1;
  const bookmarks = pageBookmarks(scene.pages);
  const next = bookmarks.findIndex(bookmark => bookmark.index > index);
  const current = next < 0 ? bookmarks.length - 1 : next - 1;
  const section = bookmarks[current];
  const chapter = section ? bookmarks.slice(0, current + 1).findLast(bookmark => bookmark.level === 1) : undefined;
  const sectionEnd = bookmarks[current + 1]?.index ?? scene.pages.length;
  return {number: first + index, last: first + scene.pages.length - 1, count: scene.pages.length,
    title: scene.title, name: scene.pages[index].name, chapter: chapter?.title ?? '', section: section?.title ?? '',
    sectionFolio: section ? (index - section.index + 1) + ' of ' + (sectionEnd - section.index) : ''};
}

export function fieldText(field: PageField, context: PageContext) {
  const values = {number: context.number, folio: context.number + ' of ' + context.last,
    count: context.count, title: context.title, 'page-name': context.name, 'chapter-title': context.chapter,
    'section-title': context.section, 'section-folio': context.sectionFolio};
  if (values[field.kind] === '' && ['chapter-title', 'section-title', 'section-folio'].includes(field.kind)) return '';
  let content = '';
  for (const glyph of String(values[field.kind] ?? '').normalize('NFC')) {
    content += printableGlyph(glyph) ? glyph : '?';
    if (content.length === 120) break;
  }
  return field.prefix + content + field.suffix;
}
