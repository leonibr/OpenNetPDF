import {layerHidden} from './layer-visibility.js';
import {storyData} from './data-text.js';
import type {DataText} from './data-text.js';
import type {SceneLayer, ScenePage, TextOffsets} from './scene-model.js';
import {textMatches} from './text-matching.js';
export {textMatches, replaceText} from './text-matching.js';

type Literal = TextOffsets & {source: number};
export type SearchTarget = {entry: SceneLayer; owner: ScenePage; trail: string[]};
type Frame = {entry: SceneLayer; target: SearchTarget; location: string; span: TextOffsets | null | undefined};
type Story = {thread: string; frames: Frame[]; locked: boolean; source: string | undefined};
type SearchSource = {
  pages: ScenePage[]; masters: ScenePage[]; graphics: ScenePage[];
  stories: Record<string, string>; storyStyles?: Parameters<typeof storyData>[0]['storyStyles'];
  storyFields?: Parameters<typeof storyData>[0]['storyFields']; tables?: Parameters<typeof layerHidden>[1];
};
type FindOptions = {
  resolveLinked: (data: DataText, literals: Literal[]) => {text: string};
  editableLine: (entry: SceneLayer) => boolean;
  spanFor: (entry: SceneLayer) => TextOffsets | null | undefined;
};
type DocumentData = {
  entry: SceneLayer; owner: ScenePage; target: SearchTarget; location: string; layer: string;
  text: string; source: string; locked: boolean; editable: boolean;
};
export type SearchDocument = DocumentData & (
  {kind: 'line'; command: SceneLayer['commands'][number]}
  | {kind: 'paragraph'; literals?: Literal[]; thread?: string; frames?: Frame[]}
);
export type SearchMatch = TextOffsets & {
  document: SearchDocument; edit: TextOffsets | null; target: SearchTarget;
  entry: SceneLayer; offset: number; location: string; layer: string;
};

export function findDocuments(scene: SearchSource, {resolveLinked, editableLine, spanFor}: FindOptions) {
  const documents: (SearchDocument | Story)[] = [];
  const stories = new Map<string, Story>();

  function visit(items: SceneLayer[], owner: ScenePage, location: string, trail: string[] = [], protectedBy: SearchTarget | null = null, hidden = false) {
    for (const entry of items) {
      const invisible = hidden || layerHidden(entry, scene.tables);
      const target = protectedBy ?? {entry, trail, owner};
      const locked = Boolean(protectedBy || entry.locked);
      const block = entry.textBlock;
      if (block?.thread) {
        let story = stories.get(block.thread);
        if (!story) {
          story = {thread: block.thread, frames: [], locked: false, source: scene.stories[block.thread]};
          stories.set(block.thread, story);
        }
        story.locked ||= locked;
        if (!invisible) {
          if (!story.frames.length) documents.push(story);
          story.frames.push({entry, target, location, span: spanFor(entry)});
        }
      } else if (!invisible && block) {
        const literals = block.dataText ? [] as Literal[] : undefined;
        const text = block.dataText && literals ? resolveLinked(block.dataText, literals).text : block.text;
        documents.push({entry, owner, target, location, layer: target.entry.name, text,
          source: block.dataText?.source ?? block.text, literals, kind: 'paragraph', editable: !locked && !block.binding, locked});
      } else if (!invisible && !entry.pageField) {
        const editable = !locked && editableLine(entry);
        for (const command of entry.commands) {
          if (command.op === 'text' && command.text)
            documents.push({entry, owner, target, location, layer: target.entry.name,
              text: command.text, source: command.text, command, kind: 'line', locked, editable});
        }
      }
      if (entry.children?.length)
        visit(entry.children, owner, location, [...trail, entry.id], locked ? target : null, invisible);
    }
  }

  scene.pages.forEach((owner, index) => visit(owner.items, owner, (index + 1) + ' · ' + owner.name));
  for (const owner of scene.masters) visit(owner.items, owner, 'Master · ' + owner.name);
  for (const owner of scene.graphics) visit(owner.items, owner, 'Graphic · ' + owner.name);

  return documents.flatMap((document): SearchDocument[] => {
    if ('kind' in document) return document.text ? [document] : [];
    const {source, frames, thread, locked} = document;
    if (typeof source !== 'string') return [];
    frames.sort((a, b) => (a.entry.textBlock?.order ?? 0) - (b.entry.textBlock?.order ?? 0));
    const first = frames[0];
    const data = storyData(scene, thread);
    const literals = data ? [] as Literal[] : undefined;
    const text = data && literals ? resolveLinked(data, literals).text : source;
    return text ? [{entry: first.entry, owner: first.target.owner, target: first.target, location: first.location,
      layer: first.target.entry.name, text, source, thread, kind: 'paragraph', editable: !locked, locked, frames, literals}] : [];
  });
}

export function findMatches(documents: readonly SearchDocument[], query: string, options: Parameters<typeof textMatches>[2]): SearchMatch[] {
  if (!query) return [];
  return documents.flatMap(document => textMatches(document.text, query, options).map(match => {
    const {start, end} = match;
    const frames = document.kind === 'paragraph' ? document.frames : undefined;
    const literals = document.kind === 'paragraph' ? document.literals : undefined;
    const frame = frames?.find(candidate => (candidate.span?.end ?? -1) > start) ?? frames?.at(-1);
    const literal = literals?.find(candidate => candidate.start <= start && candidate.end >= end);
    const edit = !document.editable ? null : literal
      ? {start: literal.source + start - literal.start, end: literal.source + end - literal.start}
      : literals ? null : match;
    return {...match, document, edit, target: frame?.target ?? document.target,
      entry: frame?.entry ?? document.entry, offset: frame?.span?.start ?? 0,
      location: frame?.location ?? document.location, layer: frame?.target.entry.name ?? document.layer};
  }));
}
