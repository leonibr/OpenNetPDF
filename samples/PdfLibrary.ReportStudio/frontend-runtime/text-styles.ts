import type {TextAppearance, TextOffsets, TextStyle} from './scene-model.js';

const sameStyle = (a: TextAppearance, b: TextAppearance) => a.font === b.font && a.color === b.color && a.scale === b.scale;

function compact(ranges: TextStyle[]) {
  const result: TextStyle[] = [];
  for (const range of ranges.sort((a, b) => a.start - b.start)) {
    if (range.start >= range.end || (range.font == null && range.color == null && range.scale == null)) continue;
    const previous = result.at(-1);
    if (previous?.end === range.start && sameStyle(previous, range))
      previous.end = range.end;
    else result.push({...range});
  }
  return result;
}

export function sliceStyles(ranges: readonly TextStyle[], start: number, end: number) {
  return ranges.filter(range => range.start < end && range.end > start).map(range =>
    ({...range, start: Math.max(range.start, start) - start, end: Math.min(range.end, end) - start}));
}

export function styleRange(ranges: readonly TextStyle[], start: number, end: number, style?: TextAppearance | null) {
  const inside = sliceStyles(ranges, start, end);
  const after = ranges.filter(range => range.end > end).map(range => ({...range, start: Math.max(range.start, end)}));
  const result = ranges.filter(range => range.start < start).map(range => ({...range, end: Math.min(range.end, start)}));
  if (style) {
    let at = start;
    for (const range of inside) {
      result.push({...style, start: at, end: range.start + start},
        {...range, ...style, start: range.start + start, end: range.end + start});
      at = range.end + start;
    }
    result.push({...style, start: at, end});
  }
  return compact(result.concat(after));
}

export function moveStyles(ranges: TextStyle[], before: string, after: string, selection?: TextOffsets | null) {
  if (!ranges.length || before === after) return ranges;
  let start = 0;
  const beforeEnd = before.length, afterEnd = after.length;
  let oldEnd = beforeEnd, newEnd = afterEnd;
  const selectionEnd = selection && selection.end + afterEnd - beforeEnd;
  if (selection && selectionEnd != null && selectionEnd >= selection.start
      && before.slice(0, selection.start) === after.slice(0, selection.start)
      && before.slice(selection.end) === after.slice(selectionEnd)) {
    start = selection.start;
    oldEnd = selection.end;
    newEnd = selectionEnd;
  } else {
    while (start < oldEnd && start < newEnd && before[start] === after[start]) start++;
    while (oldEnd > start && newEnd > start && before[oldEnd - 1] === after[newEnd - 1]) {
      oldEnd--;
      newEnd--;
    }
  }
  const preceding = sliceStyles(ranges, 0, start);
  const following = sliceStyles(ranges, oldEnd, beforeEnd)
    .map(range => ({...range, start: range.start + newEnd, end: range.end + newEnd}));
  const inherited = ranges.find(range => range.start <= start && range.end > start);
  if (inherited && newEnd > start) preceding.push({...inherited, start, end: newEnd});
  return compact(preceding.concat(following));
}

export function validStyles(ranges: unknown, length: number, fontCount: number): ranges is TextStyle[] {
  if (!Array.isArray(ranges) || ranges.length > 16000) return false;
  let last = 0;
  return ranges.every(range => {
    if (!range || !Number.isInteger(range.start) || !Number.isInteger(range.end)
        || range.start < last || range.end > length || range.end <= range.start
        || (range.font != null && (!Number.isInteger(range.font) || range.font < 0 || range.font >= fontCount))
        || (range.color != null && (!Number.isInteger(range.color) || range.color < 0 || range.color > 0xffffff))
        || (range.scale != null && (!Number.isFinite(range.scale) || range.scale < .5 || range.scale > 3))) return false;
    last = range.end;
    return true;
  });
}

export function replaceStyledRanges(ranges: readonly TextStyle[], edits: readonly TextOffsets[], replacementLength: number) {
  const result: TextStyle[] = [];
  let index = 0, position = 0, shift = 0;

  function keep(until: number) {
    while (index < ranges.length && ranges[index].start < until) {
      const range = ranges[index];
      const start = Math.max(range.start, position), end = Math.min(range.end, until);
      if (start < end) result.push({...range, start: start + shift, end: end + shift});
      if (range.end > until) break;
      index++;
    }
    position = until;
  }

  for (const {start, end} of edits) {
    keep(start);
    const style = ranges[index];
    if (replacementLength && style && style.start <= start && style.end > start)
      result.push({...style, start: start + shift, end: start + shift + replacementLength});
    position = end;
    shift += replacementLength - (end - start);
  }
  keep(Infinity);
  return compact(result);
}
