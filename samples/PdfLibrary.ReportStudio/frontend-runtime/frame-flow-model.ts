import type {SceneLayer, ScenePage, TextBlock} from './scene-model.js';

export type Frame = {
  item: SceneLayer;
  index: number;
  hidden: boolean;
  parentLocked: boolean;
  group?: Frame[];
  previous?: Frame;
  next?: Frame;
} & ({kind: 'text'; block: TextBlock} | {kind: 'table'; block: NonNullable<SceneLayer['tableFrame']>});

export function linkableText(entry: SceneLayer | undefined, asTarget = false): entry is SceneLayer & {textBlock: TextBlock} {
  if (!entry?.textBlock) return false;
  const block = entry.textBlock;
  return !entry.captionAnchor && !entry.locked && !entry.hidden && !block.binding && (!asTarget || !block.dataText);
}

export function frameFlows(pages: ScenePage[]) {
  const frames = new Map<SceneLayer, Frame>(), groups = new Map<string, Frame[]>();
  function visit(items: SceneLayer[], index: number, hidden = false, parentLocked = false) {
    for (const item of items) {
      const invisible = hidden || !!item.hidden;
      const {textBlock, tableFrame} = item;
      const location = {item, index, hidden: invisible, parentLocked};
      const frame: Frame | undefined = tableFrame ? {...location, kind: 'table', block: tableFrame}
        : textBlock ? {...location, kind: 'text', block: textBlock} : undefined;
      if (frame) {
        const key = frame.kind === 'table' ? frame.block.tableId : frame.block.thread;
        frames.set(item, frame);
        if (key) {
          const id = frame.kind + ':' + key;
          const group = groups.get(id);
          if (group) group.push(frame);
          else groups.set(id, [frame]);
        }
      }
      if (item.children) visit(item.children, index, invisible, parentLocked || !!item.locked);
    }
  }
  pages.forEach((page, index) => visit(page.items, index));
  for (const group of groups.values()) {
    group.sort((a, b) => (a.block.order ?? 0) - (b.block.order ?? 0));
    group.forEach((frame, index) => {
      frame.group = group;
      frame.previous = group[index - 1];
      frame.next = group[index + 1];
    });
  }
  return frames;
}
