import {fontForGlyph, fontForText, glyphAdvance, nativeMetrics} from './fonts.js';
import {cmd, rectCommands} from './paint-commands.js';
import {sliceStyles} from './text-styles.js';
import type {PhotoCommand} from './photo-model.js';
import type {Rect, TextBlock, TextColumns, TextStyle} from './scene-model.js';
import type {WrapBand, WrapFor} from './text-wrap.js';

type Bounds = Omit<Rect, 'height'> & {height?: number};
type Baseline = {origin: number; step: number};
export type LayoutBlock = TextBlock & {lineGrid?: Baseline | null};
type LayoutResult = {commands: PhotoCommand[]; consumed: number; lines: number; firstLineEnds?: number[]; renderedSize?: number};
type LayoutTarget = {pageHeight: number; wrapFor?: WrapFor | null};
export type Receiver = LayoutTarget & {frames: LayoutBlock[]; balancedBlock?: LayoutBlock | null};
type Continuation = {receiver?: Receiver | null; startsMidParagraph?: boolean};
type Format = {font: number; color: number; size: number; ascent: number; descent: number};
type Justification = {start: number; extra: number};
type Slot = {left: number; width: number; blocked?: boolean};

const q = (value: number) => Number(value.toFixed(6));
export const minColumnWidth = 16;
export const maxColumnCount = 4;
export const maxColumnGutter = 144;

export function minimumTextWidth(columns?: Pick<TextColumns, 'count' | 'gutter'> | null) {
  return columns ? columns.count * minColumnWidth + (columns.count - 1) * columns.gutter : minColumnWidth;
}

export function fitTextColumns(columns: TextColumns | null | undefined, width: number) {
  if (!columns) return undefined;
  const count = Math.min(columns.count, Math.floor(width / minColumnWidth));
  if (count < 2) return undefined;
  const limit = (width - count * minColumnWidth) / (count - 1);
  const gutter = Math.min(columns.gutter, maxColumnGutter, Math.floor(limit * 1e6) / 1e6);
  return {...columns, count, gutter};
}

export function validTextColumns(block: Pick<TextBlock, 'columns' | 'width' | 'height'>) {
  if (!block.columns) return false;
  const {count, gutter, balance} = block.columns;
  return Number.isInteger(count) && count >= 2 && count <= maxColumnCount
    && Number.isFinite(gutter) && gutter >= 0 && gutter <= maxColumnGutter
    && typeof balance === 'boolean'
    && Number.isFinite(block.width) && block.width >= minimumTextWidth(block.columns) - .000001 && block.width <= 2880
    && block.height != null && Number.isFinite(block.height) && block.height >= 4 && block.height <= 2880;
}

export function textColumns(block: Pick<TextBlock, 'x' | 'width'> & {columns: TextColumns}) {
  const {count, gutter} = block.columns;
  const width = (block.width - gutter * (count - 1)) / count;
  return Array.from({length: count}, (_, index) => ({
    x: block.x + index * (width + gutter), width
  }));
}

export function textFrameBounds(block: TextBlock & {height: number}): Rect;
export function textFrameBounds(block: TextBlock): Bounds;
export function textFrameBounds(block: TextBlock): Bounds {
  const {ascent} = nativeMetrics(block.font);
  return {x: block.x, y: q(block.baseline - ascent * block.size / 1000),
    width: block.width, height: block.height};
}

export function paragraphCommands(block: LayoutBlock, pageHeight: number) {
  return layoutFrame(block, pageHeight, block.text).commands;
}

export function measureRun(font: number, text: string, size: number) {
  let units = 0;
  for (const glyph of text) units += measureGlyph(font, glyph);
  return q(units * size / 1000);
}

export function fitTextLabel(value: string, font: number, size: number, width: number) {
  const normalized = value.replace(/\s+/g, ' ').trim();
  const selected = fontForText(font, normalized) ?? font;
  const content = [...normalized].map(glyph => glyphAdvance(selected, glyph) == null ? '?' : glyph).join('');
  if (measureRun(selected, content, size) <= width) return {font: selected, content};
  const ellipsis = fontForText(selected, '…') === selected ? '…' : '...';
  let end = content.length;
  while (end && measureRun(selected, content.slice(0, end).trimEnd() + ellipsis, size) > width) end--;
  return {font: selected, content: end ? content.slice(0, end).trimEnd() + ellipsis : ''};
}

export function validTextFit(block: TextBlock): block is TextBlock & {fitMinSize: number; height: number} {
  return block.fitMinSize != null && Number.isFinite(block.fitMinSize) && block.fitMinSize >= 1 && block.fitMinSize <= 500
    && block.height != null && Number.isFinite(block.height) && block.height >= 4 && block.height <= 2880
    && Number.isFinite(block.size) && block.size >= 1 && block.size <= 500
    && Number.isFinite(block.leading) && block.leading > 0 && !block.thread;
}

export function fittedTextSize(block: TextBlock) {
  return validTextFit(block) && block.fittedSize != null && Number.isFinite(block.fittedSize) ? block.fittedSize : block.size;
}

export function layoutFrame(block: LayoutBlock, pageHeight: number, text: string, styles: readonly TextStyle[] = block.styles ?? [],
  wrapFor: WrapFor | null = null, continuation: Continuation | null = null): LayoutResult {
  if (!validTextFit(block)) return layoutFixedFrame(block, pageHeight, text, styles, wrapFor, false, continuation);
  const minimum = Math.min(block.fitMinSize, block.size);
  let result = {...layoutFixedFrame(block, pageHeight, text, styles, wrapFor, true), renderedSize: block.size};
  if (result.consumed === text.length || minimum === block.size) return result;

  const top = textFrameBounds(block).y;
  const ascent = nativeMetrics(block.font).ascent;
  function atSize(size: number) {
    const fitted = {...block, size, leading: q(block.leading * size / block.size),
      baseline: q(top + ascent * size / 1000)};
    return {...layoutFixedFrame(fitted, pageHeight, text, styles, wrapFor, true), renderedSize: size};
  }

  result = atSize(minimum);
  if (result.consumed !== text.length) return result;
  // Search in quarter-point increments and keep the best layout that actually fits.
  let low = 1, high = Math.ceil((block.size - minimum) * 4) - 1;
  while (low <= high) {
    const middle = Math.floor((low + high) / 2);
    const candidate = atSize(q(minimum + middle / 4));
    if (candidate.consumed === text.length) {
      result = candidate;
      low = middle + 1;
    } else high = middle - 1;
  }
  return result;
}

function layoutFixedFrame(block: LayoutBlock, pageHeight: number, text: string, styles: readonly TextStyle[],
  wrapFor: WrapFor | null | undefined, requireFullWidth = false, continuation: Continuation | null = null, recordFirst = false): LayoutResult {
  const columns = block.columns ? textColumns({...block, columns: block.columns}) : [block];
  const startsMidParagraph = continuation?.startsMidParagraph ?? false;
  const continuesAt = (offset: number) => offset ? text[offset - 1] !== '\n' : startsMidParagraph;
  function place(column: LayoutBlock, offset: number, lineEnds?: number[], lineLimit = Infinity, target: LayoutTarget = {pageHeight, wrapFor}) {
    return layoutColumn(column, target.pageHeight, text.slice(offset), sliceStyles(styles, offset, text.length),
      target.wrapFor?.(column), requireFullWidth, lineEnds, lineLimit, continuesAt(offset));
  }

  function receivingColumns(column: LayoutBlock, index: number): Receiver | null | undefined {
    if (index + 1 < columns.length) {
      return {frames: columns.slice(index + 1).map(dimensions => ({...column, ...dimensions})), pageHeight, wrapFor};
    }
    return continuation?.receiver;
  }

  function flow(height: number | undefined, protect = true): LayoutResult {
    const commands: PhotoCommand[] = [];
    let consumed = 0, lines = 0;
    let firstLineEnds: number[] | undefined;
    for (const [index, {x, width}] of columns.entries()) {
      if (consumed === text.length) break;
      const column = {...block, x, width, height};
      const receiver = protect && block.keepParagraphLines ? receivingColumns(column, index) : null;
      const lineEnds: number[] | undefined = receiver || (recordFirst && !firstLineEnds) ? [] : undefined;
      let result = place(column, consumed, lineEnds);
      if (receiver && lineEnds?.length && consumed + result.consumed < text.length) {
        const probe = (offset: number, limit: number) => {
          if (receiver.balancedBlock) {
            const candidate = layoutFixedFrame(receiver.balancedBlock, receiver.pageHeight, text.slice(offset),
              sliceStyles(styles, offset, text.length), receiver.wrapFor, false,
              {startsMidParagraph: continuesAt(offset)}, true);
            return (candidate.firstLineEnds ?? []).slice(0, limit).map(end => offset + end);
          }
          for (const frame of receiver.frames) {
            const ends: number[] = [];
            place(frame, offset, ends, limit, receiver);
            if (ends.length) return ends.map(end => offset + end);
          }
          return [];
        };
        const limit = protectedLineCount(text, consumed, lineEnds, probe, continuation?.startsMidParagraph);
        if (limit < lineEnds.length) {
          result = place(column, consumed, undefined, limit);
          lineEnds.length = limit;
        }
      }
      if (recordFirst && !firstLineEnds && lineEnds?.length) firstLineEnds = lineEnds;
      commands.push(...result.commands);
      consumed += result.consumed;
      lines += result.lines;
    }
    return recordFirst ? {commands, consumed, lines, firstLineEnds} : {commands, consumed, lines};
  }

  if (!block.columns && (!block.keepParagraphLines || !continuation?.receiver || !text.length))
    return layoutColumn(block, pageHeight, text, styles, wrapFor?.(block), requireFullWidth, undefined, Infinity,
      startsMidParagraph);
  let result = flow(block.height);
  if (!continuation && block.keepParagraphLines && result.consumed < text.length) {
    const unprotected = flow(block.height, false);
    if (unprotected.consumed > result.consumed) result = unprotected;
  }
  if (!block.columns?.balance || block.height == null || !text.length || result.consumed < text.length) return result;
  // Find the shortest shared column height that fits the remaining story.
  // Quarter-point resolution keeps the search bounded on long frames.
  let low = 16, high = Math.floor(block.height * 4);
  while (low <= high) {
    const middle = Math.floor((low + high) / 2);
    const candidate = flow(middle / 4);
    if (candidate.consumed === text.length) {
      result = candidate;
      high = middle - 1;
    } else low = middle + 1;
  }
  return result;
}

// Each explicit newline ends a paragraph. Consider only lines in the paragraph
// touching the break, and leave the current column usable if protection cannot fit.
function protectedLineCount(text: string, start: number, ends: number[], probe: (offset: number, limit: number) => number[], startsMidParagraph?: boolean) {
  const count = ends.length;
  const split = start + ends[count - 1];
  if (text[split - 1] === '\n') return count;
  const paragraphStart = text.lastIndexOf('\n', split - 1) + 1;
  const newline = text.indexOf('\n', split);
  const paragraphEnd = newline < 0 ? text.length : newline;
  if (!text.slice(split, paragraphEnd).trim()) return count;

  const first = ends.findIndex(end => start + end > paragraphStart);
  const outgoing = count - first;
  const startsHere = paragraphStart >= start && (paragraphStart > 0 || !startsMidParagraph);
  const orphan = outgoing === 1 && startsHere;
  if (!orphan) {
    const [nextEnd] = probe(split, 1);
    if (!(nextEnd >= paragraphEnd)) return count;
  }

  const keep = !orphan && outgoing >= 3 ? count - 1 : first;
  if (keep < 1) return count;
  const moved = start + ends[keep - 1];
  const [nextEnd, secondEnd] = probe(moved, 2);
  const fitsWhole = startsHere && moved === paragraphStart && nextEnd >= paragraphEnd;
  return fitsWhole || (nextEnd < paragraphEnd && secondEnd !== undefined) ? keep : count;
}

function alignBaseline(baseline: number, grid?: Baseline | null) {
  if (!grid) return baseline;
  const steps = Math.max(0, Math.ceil((baseline - grid.origin - .000001) / grid.step));
  return grid.origin + steps * grid.step;
}

function paragraphGap(block: LayoutBlock, text: string, next: number) {
  return text[next - 1] === '\n' ? block.spaceAfter ?? 0 : 0;
}

function lineIndent(block: LayoutBlock, text: string, offset: number, startsMidParagraph: boolean) {
  const first = offset === 0 ? !startsMidParagraph : text[offset - 1] === '\n';
  const indent = first ? block.firstLineIndent : block.hangingIndent;
  return Math.min(indent ?? 0, Math.max(0, block.width - minColumnWidth));
}

function lineJustification(block: LayoutBlock, text: string, start: number, end: number, next: number, available: number, advance: number, horizontalScale: number) {
  if (block.alignment !== 'justify' || next === text.length || text[next - 1] === '\n') return null;
  const line = text.slice(start, end).trimStart();
  const spaces = line.split(' ').length - 1;
  if (!spaces) return null;
  const extra = (available - advance) / spaces;
  // Large gaps make narrow columns and short wrap slots harder to read.
  if (extra <= .000001 || extra > block.size * horizontalScale / 2) return null;
  return {start: end - line.length, extra};
}

function layoutColumn(block: LayoutBlock, pageHeight: number, text: string, styles: readonly TextStyle[],
  wrap: WrapBand | null | undefined, requireFullWidth: boolean, lineEnds: number[] | undefined, lineLimit: number, startsMidParagraph: boolean): LayoutResult {
  if (wrap || styles.length || /[^\x20-\x7e\n]/.test(text))
    return layoutStyledFrame(block, pageHeight, text, styles, wrap, requireFullWidth, lineEnds, lineLimit, startsMidParagraph);
  const commands: PhotoCommand[] = [];
  const {font, size, x, width, leading, color = 0, height} = block;
  const {ascent, descent} = nativeMetrics(font);
  const firstBaseline = block.baseline;
  const lastBaseline = height == null ? Infinity : firstBaseline + height - (ascent - descent) * size / 1000;
  let baseline = alignBaseline(firstBaseline, block.lineGrid), at = 0, lines = 0;
  const fonts = fontPlan(text, font);
  const horizontalScale = q((block.characterWidth ?? 100) / 100);
  if (height != null) {
    commands.push(cmd('push'), ...rectCommands(q(x), q(pageHeight - textFrameBounds(block).y - height),
      q(width), q(height)).map(c => ({...c, values: c.values.map(q)})), cmd('clip'), cmd('end'));
  }
  commands.push(cmd('rgb', [16, 8, 0].map(shift => q(((color >> shift) & 255) / 255))));

  while (at < text.length && lines < lineLimit && baseline <= lastBaseline + .000001) {
    const indent = lineIndent(block, text, at, startsMidParagraph);
    const available = width - indent;
    const {end, next} = lineBreak(text, at, available, index =>
      measureGlyph(fonts[index], text[index]) * size / 1000 * horizontalScale);
    const line = text.slice(at, end).replace(/ +$/, '');
    const advance = plannedWidth(line, fonts, at, size) * horizontalScale;
    if (requireFullWidth && advance > available + .000001) break;
    let left = x + indent;
    if (block.alignment === 'center') left += (available - advance) / 2;
    if (block.alignment === 'right') left += available - advance;
    const justification = lineJustification(block, text, at, at + line.length, next, available, advance, horizontalScale);
    drawRun(commands, fonts, at, size, line, left, pageHeight - baseline, horizontalScale, justification);
    at = next;
    lineEnds?.push(at);
    lines++;
    baseline = alignBaseline(baseline + leading + paragraphGap(block, text, at), block.lineGrid);
  }
  if (height != null) commands.push(cmd('pop'));
  return {commands, consumed: at, lines};
}

function layoutStyledFrame(block: LayoutBlock, pageHeight: number, text: string, styles: readonly TextStyle[],
  wrap: WrapBand | null | undefined, requireFullWidth: boolean, lineEnds: number[] | undefined, lineLimit: number, startsMidParagraph: boolean): LayoutResult {
  const commands: PhotoCommand[] = [];
  const frame = textFrameBounds(block);
  const height = block.height;
  const bottom = height == null ? Infinity : frame.y + height;
  if (height != null) {
    commands.push(cmd('push'), ...rectCommands(q(frame.x), q(pageHeight - bottom), q(frame.width), q(height))
      .map(command => ({...command, values: command.values.map(q)})), cmd('clip'), cmd('end'));
  }
  const base = makeFormat(block.font, block.color ?? 0, block.size);
  const formats = Array<Format>(text.length).fill(base);
  for (const range of styles) {
    const font = range.font ?? block.font;
    const size = q(Math.max(1, Math.min(500, block.size * (range.scale ?? 1))));
    formats.fill(makeFormat(font, range.color ?? block.color ?? 0, size), range.start, range.end);
  }

  const fonts: number[] = [];
  for (let start = 0; start < text.length;) {
    let end = start + 1;
    while (end < text.length && formats[start] === formats[end]) end++;
    for (const font of fontPlan(text.slice(start, end), formats[start].font, block.glyphFallback)) fonts.push(font);
    start = end;
  }

  let at = 0, lines = 0, previousDescent = 0;
  let baseline = block.baseline;
  let color: number | null = null;
  let wrapAscent = base.ascent, wrapDescent = base.descent;
  const horizontalScale = q((block.characterWidth ?? 100) / 100);
  const advanceOf = (index: number) => measureGlyph(fonts[index], text[index]) * formats[index].size / 1000 * horizontalScale;
  if (wrap) {
    const measured = new Map();
    for (const [index, format] of formats.entries()) {
      const key = fonts[index] + '/' + format.size;
      if (measured.has(key)) continue;
      const metrics = makeFormat(fonts[index], format.color, format.size);
      measured.set(key, metrics);
      wrapAscent = Math.max(wrapAscent, metrics.ascent);
      wrapDescent = Math.max(wrapDescent, metrics.descent);
    }
    baseline = alignBaseline(Math.max(baseline, frame.y + wrapAscent), block.lineGrid);
  }
  const step = block.fixedLeading ? block.leading : Math.max(block.leading, wrapAscent + wrapDescent);
  while (at < text.length && lines < lineLimit) {
    const slot: Slot = wrap ? wrap(baseline - wrapAscent, baseline + wrapDescent) : {left: block.x, width: block.width};
    if (wrap && baseline + wrapDescent > bottom + .000001) break;
    const indent = lineIndent(block, text, at, startsMidParagraph);
    const leftEdge = Math.max(slot.left, block.x + indent);
    const available = slot.width - (leftEdge - slot.left);
    if (slot.blocked && available < Math.max(advanceOf(at), Math.min(block.width, block.size * 2))) {
      baseline = alignBaseline(baseline + step, block.lineGrid);
      continue;
    }
    const {end, next} = lineBreak(text, at, available, advanceOf);
    const finish = at + text.slice(at, end).replace(/ +$/, '').length;
    const fragments = [];
    let advance = 0, ascent = base.ascent, descent = base.descent;
    for (let start = at; start < finish;) {
      const format = formats[start];
      let end = start + 1;
      const selected = fonts[start];
      while (end < finish && formats[end] === format && fonts[end] === selected) end++;
      const value = text.slice(start, end);
      const extent = plannedWidth(value, fonts, start, format.size) * horizontalScale;
      fragments.push({format, value, extent, start});
      advance += extent;
      const metrics = selected === format.font ? format : makeFormat(selected, format.color, format.size);
      ascent = Math.max(ascent, metrics.ascent);
      descent = Math.max(descent, metrics.descent);
      start = end;
    }
    if (!wrap) {
      const lineStep = block.fixedLeading ? block.leading : Math.max(block.leading, previousDescent + ascent);
      const minimum = lines === 0 ? Math.max(baseline, frame.y + ascent)
        : baseline + lineStep + paragraphGap(block, text, at);
      baseline = alignBaseline(minimum, block.lineGrid);
    }
    if (baseline + descent > bottom + .000001 || (requireFullWidth && advance > available + .000001)) break;
    let left = leftEdge;
    if (block.alignment === 'center') left += (available - advance) / 2;
    if (block.alignment === 'right') left += available - advance;
    const justification = lineJustification(block, text, at, finish, next, available, advance, horizontalScale);
    for (const {format, value, extent, start} of fragments) {
      if (format.color !== color) {
        color = format.color;
        commands.push(cmd('rgb', [16, 8, 0].map(shift => q(((format.color >> shift) & 255) / 255))));
      }
      const extra = drawRun(commands, fonts, start, format.size, value, left, pageHeight - baseline, horizontalScale, justification);
      left += extent + extra;
    }
    at = next;
    lineEnds?.push(at);
    lines++;
    previousDescent = descent;
    if (wrap) baseline = alignBaseline(baseline + step + paragraphGap(block, text, at), block.lineGrid);
  }
  if (block.height != null) commands.push(cmd('pop'));
  return {commands, consumed: at, lines};
}

function makeFormat(font: number, color: number, size: number): Format {
  const metrics = nativeMetrics(font);
  return {font, color, size, ascent: metrics.ascent * size / 1000, descent: -metrics.descent * size / 1000};
}

function lineBreak(text: string, start: number, width: number, advance: (index: number) => number) {
  let end = start, used = 0, lastSpace = -1;
  for (; end < text.length && text[end] !== '\n'; end++) {
    const glyph = text[end], extent = advance(end);
    if (used + extent > width + .000001) {
      if (glyph === ' ') return {end, next: end + 1};
      if (lastSpace > start) return {end: lastSpace, next: lastSpace + 1};
      const stop = Math.max(start + 1, end);
      return {end: stop, next: stop};
    }
    if (glyph === ' ') lastSpace = end;
    used += extent;
  }
  return {end, next: text[end] === '\n' ? end + 1 : end};
}

function measureGlyph(font: number, glyph: string) {
  const selected = fontForGlyph(font, glyph);
  return (selected == null ? glyphAdvance(font, '?') : glyphAdvance(selected, glyph)) ?? 0;
}

function fontPlan(text: string, preferred: number, glyphFallback = false) {
  const fonts = Array<number>(text.length).fill(preferred);
  if (!/[^\x20-\x7e\n]/.test(text)) return fonts;
  for (const word of text.matchAll(/[^ \n]+/g)) {
    const selected = glyphFallback ? null : fontForText(preferred, word[0]);
    if (selected != null) fonts.fill(selected, word.index, word.index + word[0].length);
    else for (let offset = 0; offset < word[0].length; offset++)
      fonts[word.index + offset] = fontForGlyph(preferred, word[0][offset]) ?? preferred;
  }
  return fonts;
}

function plannedWidth(text: string, fonts: readonly number[], start: number, size: number) {
  let units = 0;
  for (let index = 0; index < text.length; index++)
    units += measureGlyph(fonts[start + index], text[index]);
  return q(units * size / 1000);
}

function drawRun(commands: PhotoCommand[], fonts: readonly number[], start: number, size: number, text: string,
  left: number, baseline: number, horizontalScale: number, justification: Justification | null) {
  let buffer = '', expandedSpaces = 0;
  let selected: number | undefined;
  function flush() {
    if (!buffer || selected === undefined) return;
    const extent = measureRun(selected, buffer, size);
    if (horizontalScale === 1) commands.push(cmd('text', [selected, q(left), q(baseline), size, extent], buffer));
    else {
      commands.push(cmd('push'), cmd('matrix', [q(horizontalScale), 0, 0, 1, q(left), 0]),
        cmd('text', [selected, 0, q(baseline), size, extent], buffer), cmd('pop'));
    }
    left += extent * horizontalScale;
    buffer = '';
  }
  for (let index = 0; index < text.length; index++) {
    const glyph = text[index], candidate = fonts[start + index];
    if (candidate !== selected) {
      flush();
      selected = candidate;
    }
    buffer += glyphAdvance(candidate, glyph) == null ? '?' : glyph;
    if (justification && glyph === ' ' && start + index >= justification.start) {
      flush();
      left += justification.extra;
      expandedSpaces++;
    }
  }
  flush();
  return expandedSpaces * (justification?.extra ?? 0);
}
