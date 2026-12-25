import type {PDFPageProxy} from 'pdfjs-dist';

type TextPage = Pick<PDFPageProxy, 'streamTextContent'>;
type Token = {word: string; separator: string};
type RunKind = 'same' | 'before' | 'after';
type Run = {kind: RunKind; words: string[]};
type WordRuns = {runs: Run[]; start: number};
export type TextPart = {text: string; changed: boolean};
export type TextChange = {before: TextPart[]; after: TextPart[]};
export type TextComparison = {hasText: boolean; changes: TextChange[]};

const maxCharacters = 250_000;
const maxAlignmentCells = 4_000_000;
const contextWords = 6;

async function readPageText(page: TextPage, signal: AbortSignal) {
  const reader = page.streamTextContent().getReader();
  const cancel = () => { void reader.cancel().catch(() => {}); };
  signal.addEventListener('abort', cancel, {once: true});
  try {
    signal.throwIfAborted();
    const parts: string[] = [];
    let characters = 0;
    while (true) {
      const {value, done} = await reader.read();
      signal.throwIfAborted();
      if (done || !value) break;
      for (const item of value.items) {
        if (!('str' in item)) continue;
        const {str, hasEOL} = item;
        if (!str && !hasEOL) continue;
        const part = (str ?? '') + (hasEOL ? '\n' : '');
        characters += part.length;
        if (characters > maxCharacters) throw Error('This page has too much text to compare in the browser.');
        parts.push(part);
      }
    }
    return parts.join('').normalize('NFC');
  } finally {
    signal.removeEventListener('abort', cancel);
    cancel();
    reader.releaseLock();
  }
}

function wordRuns(before: string[], after: string[]): WordRuns {
  let prefix = 0, suffix = 0;
  while (prefix < before.length && before[prefix] === after[prefix]) prefix++;
  while (suffix < before.length - prefix && suffix < after.length - prefix
    && before[before.length - suffix - 1] === after[after.length - suffix - 1]) suffix++;
  const previous = before.slice(prefix, before.length - suffix);
  const current = after.slice(prefix, after.length - suffix);
  const width = current.length + 1;
  const runs: Run[] = [];
  function append(kind: RunKind, words: string[]) {
    if (!words.length) return;
    const last = runs.at(-1);
    if (last?.kind === kind) last.words = last.words.concat(words);
    else runs.push({kind, words});
  }
  const start = Math.max(0, prefix - contextWords);
  append('same', before.slice(start, prefix));

  if (!previous.length || !current.length || (previous.length + 1) * width > maxAlignmentCells) {
    append('before', previous);
    append('after', current);
  } else {
    // The global matching prefix and suffix are already removed. Bound the
    // remaining LCS work and show the entire changed section when it is too large.
    const lengths = new Uint32Array((previous.length + 1) * width);
    for (let i = previous.length - 1; i >= 0; i--)
      for (let j = current.length - 1; j >= 0; j--) {
        const at = i * width + j;
        lengths[at] = previous[i] === current[j] ? 1 + lengths[at + width + 1]
          : Math.max(lengths[at + width], lengths[at + 1]);
      }
    let i = 0, j = 0;
    function word(kind: RunKind, value: string) {
      const last = runs.at(-1);
      if (last?.kind === kind) last.words.push(value);
      else runs.push({kind, words: [value]});
    }
    while (i < previous.length && j < current.length) {
      if (previous[i] === current[j]) {
        word('same', previous[i++]);
        j++;
      } else if (lengths[(i + 1) * width + j] >= lengths[i * width + j + 1]) word('before', previous[i++]);
      else word('after', current[j++]);
    }
    append('before', previous.slice(i));
    append('after', current.slice(j));
  }
  if (suffix) append('same', before.slice(before.length - suffix, before.length - suffix + contextWords));
  return {runs, start};
}

function snippets(before: Token[], after: Token[], {runs, start}: WordRuns) {
  const changes: TextChange[] = [];
  let beforeAt = start, afterAt = start;
  let snippet: TextChange | null = null;
  let lead: {before: Token[]; after: Token[]} = {before: [], after: []};
  function finish() {
    if (!snippet) return;
    for (const parts of [snippet.before, snippet.after]) {
      const last = parts.at(-1);
      if (last) last.text = last.text.trimEnd();
    }
    changes.push(snippet);
    snippet = null;
  }
  function part(side: keyof TextChange, words: Token[], changed: boolean) {
    if (snippet && words.length) snippet[side].push({text: words.map(({word, separator}) => word + separator).join(''), changed});
  }
  for (const {kind, words} of runs) {
    const previous = kind !== 'after' ? before.slice(beforeAt, beforeAt + words.length) : [];
    const current = kind !== 'before' ? after.slice(afterAt, afterAt + words.length) : [];
    beforeAt += previous.length;
    afterAt += current.length;
    if (kind === 'same') {
      if (words.length > 2 * contextWords && snippet) {
        part('before', previous.slice(0, contextWords), false);
        part('after', current.slice(0, contextWords), false);
        finish();
      }
      if (snippet) {
        part('before', previous, false);
        part('after', current, false);
      } else lead = {before: previous.slice(-contextWords), after: current.slice(-contextWords)};
    } else {
      if (!snippet) {
        snippet = {before: [], after: []};
        part('before', lead.before, false);
        part('after', lead.after, false);
      }
      part('before', previous, true);
      part('after', current, true);
    }
  }
  finish();
  return changes;
}

function words(text: string) {
  return Array.from(text.matchAll(/(\S+)(\s*)/gu),
    ([, word, separator]) => ({word, separator: separator.includes('\n') ? '\n' : ' '}));
}

export async function pageTextStatus(reference: TextPage, current: TextPage, signal: AbortSignal) {
  const [previous, revised] = await Promise.all([readPageText(reference, signal), readPageText(current, signal)]);
  const normalize = (text: string) => text.trim().replace(/\s+/gu, ' ');
  const before = normalize(previous), after = normalize(revised);
  return !before && !after ? 'empty' : before === after ? 'same' : 'changed';
}

export async function comparePageText(reference: TextPage, current: TextPage, signal: AbortSignal): Promise<TextComparison> {
  const [before, after] = (await Promise.all([readPageText(reference, signal), readPageText(current, signal)])).map(words);
  return {hasText: Boolean(before.length || after.length),
    changes: snippets(before, after, wordRuns(before.map(token => token.word), after.map(token => token.word)))};
}
