import type {StructTreeContent, StructTreeNode, TextContent} from 'pdfjs-dist/types/src/display/api.js';
import {proofPageText, type TextSnapshot} from './proof-text.js';

export type ReadingEntry = {id: number; parent: number | null; depth: number; role: string;
  text: string; hasChildren: boolean; items: number[]};
export type ProofReadingState = {page: number; entries: ReadingEntry[]; status: string};
export type ProofReadingCommand = {type: 'close'} | {type: 'select'; id: number};
type ReadingSnapshot = TextSnapshot & {reading: Map<number, Promise<ReadingEntry[]>>};
type Mark = {id?: string; artifact: boolean};
type Segment = {index: number; text: string; lineEnd: boolean};

const containers = new Set(['Root', 'Document', 'Part', 'Sect', 'Div']);
const roles = new Map([['P', 'Paragraph'], ['H1', 'Heading 1'], ['H2', 'Heading 2'], ['H3', 'Heading 3'],
  ['H4', 'Heading 4'], ['H5', 'Heading 5'], ['H6', 'Heading 6'], ['H', 'Heading'],
  ['TR', 'Row'], ['TH', 'Header cell'], ['TD', 'Data cell'], ['L', 'List'], ['LI', 'List item']]);
const excerpt = (value: unknown) => typeof value === 'string' ? value.replace(/\s+/gu, ' ').trim().slice(0, 500) : '';

export function proofReadingOrder(snapshot: ReadingSnapshot, index: number) {
  const cached = snapshot.reading.get(index);
  if (cached) return cached;
  const reading = snapshot.document.getPage(index + 1).then(async page => {
    const [tree, {content}] = await Promise.all([page.getStructTree(), proofPageText(snapshot, index, page)]);
    return taggedText(tree, content.items);
  });
  snapshot.reading.set(index, reading);
  return reading;
}

function taggedText(tree: StructTreeNode | null, items: TextContent['items']): ReadingEntry[] {
  const nodes: ReadingEntry[] = [], byContent = new Map<string, Segment[]>(), stack: Mark[] = [];
  let textIndex = 0;
  for (const item of items) {
    if ('type' in item) {
      if (item.type === 'beginMarkedContent' || item.type === 'beginMarkedContentProps')
        stack.push({id: item.id, artifact: 'tag' in item && item.tag === 'Artifact'});
      else if (item.type === 'endMarkedContent') stack.pop();
    } else if (typeof item.str === 'string') {
      if ((item.str || item.hasEOL) && !stack.some(mark => mark.artifact)) {
        const id = stack.findLast(mark => mark.id)?.id;
        if (id) {
          const segments = byContent.get(id) ?? [];
          segments.push({index: textIndex, text: item.str, lineEnd: item.hasEOL});
          byContent.set(id, segments);
        }
      }
      textIndex++;
    }
  }

  function visit(node: StructTreeNode | StructTreeContent, parent: ReadingEntry | null): Segment[] {
    if ('type' in node) return node.type === 'content' ? byContent.get(node.id) ?? [] : [];
    if (!node.role || node.role === 'Artifact') return [];
    if (containers.has(node.role)) return (node.children ?? []).flatMap(child => visit(child, parent));
    const entry: ReadingEntry = {id: nodes.length + 1, parent: parent?.id ?? null,
      depth: parent ? parent.depth + 1 : 0, role: roles.get(node.role) ?? node.role, hasChildren: false, text: '', items: []};
    nodes.push(entry);
    if (parent) parent.hasChildren = true;
    const firstChild = nodes.length;
    const segments = (node.children ?? []).flatMap(child => visit(child, entry));
    entry.items = [...new Set(segments.map(({index}) => index))];
    const rowName = node.role === 'TR' ? nodes.slice(firstChild).find(child => child.parent === entry.id && child.text)?.text : '';
    entry.text = excerpt('alt' in node ? node.alt : undefined)
      || excerpt('actualText' in node ? node.actualText : undefined) || rowName || (!entry.hasChildren
      ? excerpt(segments.map(({text, lineEnd}) => text + (lineEnd ? ' ' : '')).join('')) : '');
    return segments;
  }

  if (tree) visit(tree, null);
  return nodes;
}
