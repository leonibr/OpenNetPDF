import type {TextOffsets} from './scene-model.js';

const wordCharacter = /[\p{L}\p{M}\p{N}_]/u;

export function textMatches(text: string, query: string, {matchCase, wholeWords}: {matchCase: boolean; wholeWords: boolean}): TextOffsets[] {
  if (!query) return [];
  const literal = query.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const pattern = new RegExp(literal, matchCase ? 'gu' : 'giu');
  const matches: TextOffsets[] = [];
  for (const match of text.matchAll(pattern)) {
    const start = match.index, end = start + match[0].length;
    if (wholeWords && (wordCharacter.test(text[start - 1] ?? '') || wordCharacter.test(text[end] ?? '')))
      continue;
    matches.push({start, end});
  }
  return matches;
}

export function replaceText(text: string, edits: readonly TextOffsets[], replacement: string) {
  const parts = [];
  let start = 0;
  for (const edit of edits) {
    parts.push(text.slice(start, edit.start), replacement);
    start = edit.end;
  }
  parts.push(text.slice(start));
  return parts.join('');
}
