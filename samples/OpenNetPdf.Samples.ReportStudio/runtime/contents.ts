import {nativeMetrics} from './fonts.js';
import {walkItems} from './graphics.js';
import {pageBookmarks} from './navigation.js';
import {printableGlyph} from './report-text.js';
import {cmd, parseColor} from './scene.js';
import {fitTextLabel, measureRun} from './text-layout.js';

import type {PhotoCommand} from './photo-model.js';
import type {ContentsFrame, Link, SceneLayer, ScenePage} from './scene-model.js';

type ContentsReport = {pages: ScenePage[]; firstPageNumber?: number};
type ContentsEntry = {title: string; level: number; number: string; target?: string};

const round = (number: number) => Number(number.toFixed(6));

export function validContents(value: unknown, fontCount: number): value is ContentsFrame {
  if (!value || typeof value !== 'object') return false;
  const frame = value as Readonly<Record<string, unknown>>;
  const range = (value: unknown, min: number, max: number) => typeof value === 'number'
    && Number.isFinite(value) && value >= min && value <= max;
  return range(frame.x, -10000, 10000) && range(frame.y, -10000, 10000)
    && range(frame.width, 16, 2880) && range(frame.height, 4, 2880)
    && Number.isInteger(frame.font) && range(frame.font, 0, fontCount - 1)
    && range(frame.size, 6, 144) && range(frame.leading, 6, 288)
    && typeof frame.maxLevel === 'number' && [1, 2, 3].includes(frame.maxLevel)
    && typeof frame.color === 'string' && /^#[0-9a-f]{6}$/i.test(frame.color)
    && typeof frame.leaders === 'boolean';
}

export function contentsEntries(report: ContentsReport, owner: ScenePage) {
  const first = report.firstPageNumber ?? 1;
  return pageBookmarks(report.pages).filter(({index}) => report.pages[index] !== owner &&
    (!owner.id || report.pages[index].id !== owner.id)).map(bookmark => ({
    ...bookmark, target: report.pages[bookmark.index].id, number: String(first + bookmark.index)
  }));
}

export function layoutContents(frame: ContentsFrame, entries: readonly ContentsEntry[], pageHeight: number) {
  const rows = entries.filter(entry => entry.level <= frame.maxLevel);
  const {x, y, width, height, font, size, color} = frame;
  const {ascent, descent} = nativeMetrics(font);
  const inkHeight = (ascent - descent) * size / 1000;
  const lineHeight = Math.max(frame.leading, inkHeight);
  const baselineOffset = (lineHeight - inkHeight) / 2 + ascent * size / 1000;
  const right = x + width;
  const numberLeft = right - Math.max(0, ...rows.map(row => measureRun(font, row.number, size)));
  const gap = size * .8;
  const commands: PhotoCommand[] = [], links: Link[] = [];
  let shown = 0;
  for (const [index, row] of rows.entries()) {
    if ((index + 1) * lineHeight > height + .000001) break;
    const left = x + (row.level - 1) * size * 1.2;
    const titleWidth = numberLeft - gap - left;
    if (titleWidth <= 0) break;
    const printable = [...row.title.normalize('NFC')].map(glyph => printableGlyph(glyph) ? glyph : '?').join('');
    const title = fitTextLabel(printable, font, size, titleWidth);
    if (!title.content) break;
    const top = y + index * lineHeight;
    const baseline = round(pageHeight - top - baselineOffset);
    const titleAdvance = measureRun(title.font, title.content, size);
    const numberAdvance = measureRun(font, row.number, size);
    commands.push(cmd('rgb', parseColor(color)), cmd('text', [title.font, round(left), baseline, size, titleAdvance], title.content));
    const leaderStart = left + titleAdvance + gap / 2, leaderEnd = right - numberAdvance - gap / 2;
    if (frame.leaders && leaderEnd - leaderStart >= 5) {
      const elevation = round(baseline + size * .09);
      commands.push(cmd('push'), cmd('stroke-rgb', parseColor(color)), cmd('stroke-style', [.6, .55, 1, 0, .6, 2.1]),
        cmd('move', [round(leaderStart), elevation]), cmd('line', [round(leaderEnd), elevation]),
        cmd('stroke'), cmd('pop'));
    }
    commands.push(cmd('text', [font, round(right - numberAdvance), baseline, size, numberAdvance], row.number));
    if (row.target) links.push({x: round(left), y: round(top), width: round(right - left), height: round(lineHeight), target: row.target});
    shown++;
  }
  return {commands, links, shown, overflow: rows.length - shown};
}

export function materializeContents<Report extends ContentsReport>(report: Report): Report {
  if (!report.pages.some(page => [...walkItems(page.items)].some(item => item.contents))) return report;
  return {...report, pages: report.pages.map(owner => {
    const entries = contentsEntries(report, owner);
    function materialize(item: SceneLayer, inheritedHeight: number): SceneLayer[] {
      const height = item.sourceHeight ?? inheritedHeight;
      if (!item.contents) return item.children
        ? [{...item, children: item.children.flatMap(child => materialize(child, height))}]
        : [item];
      const {commands, links} = layoutContents(item.contents, entries, height);
      const {x, y, scaleX, scaleY, rotation, basis, hidden} = item;
      const annotations = links.map((link, index) => ({
        id: item.id + '-link-' + index, kind: 'link', name: 'Contents link',
        x, y, scaleX, scaleY, rotation, basis, hidden, commands: [], link
      }));
      return [{...item, commands}, ...annotations];
    }
    return {...owner, items: owner.items.flatMap(item => materialize(item, owner.height))};
  })};
}
