import type {CaptionAnchor, SceneLayer} from './scene-model.js';

export const maxCaptionGap = 144;
const validItemId = (id: unknown) => typeof id === 'string' && id.length > 0 && id.length <= 128;
const noCaptions = new Map<never, never>();

export function canCaptionPhoto(entry: SceneLayer | undefined) {
  return entry?.kind === 'image' && validItemId(entry.id) && !entry.children?.length
    && entry.commands.some(command => command?.op === 'image');
}

export function canAnchorCaption(entry: SceneLayer | undefined) {
  const block = entry?.textBlock;
  return entry?.kind === 'paragraph' && block && !block.thread && !block.binding && !block.columns
    && !entry.children?.length && block.height !== undefined && Number.isFinite(block.height) && block.height >= 4 && block.height <= 2880
    && Number.isFinite(block.size) && block.size >= 1 && block.size <= 500
    && Number.isFinite(block.leading) && block.leading > 0 && Number.isInteger(block.font)
    && typeof block.text === 'string';
}

export function validCaptionAnchor(entry: SceneLayer) {
  const anchor = entry.captionAnchor;
  return canAnchorCaption(entry) && anchor && validItemId(anchor.photoId)
    && ['above', 'below'].includes(anchor.position)
    && Number.isFinite(anchor.gap) && anchor.gap >= 0 && anchor.gap <= maxCaptionGap;
}

export function captionPhotos<Item extends SceneLayer>(items: Item[]): ReadonlyMap<Item, Item | undefined> {
  if (!items.some(entry => entry.captionAnchor)) return noCaptions;
  const photos = new Map(items.filter(canCaptionPhoto).map(entry => [entry.id, entry]));
  return new Map(items.filter((entry): entry is Item & {captionAnchor: CaptionAnchor} => !!entry.captionAnchor)
    .map(entry => [entry, photos.get(entry.captionAnchor.photoId)]));
}

export function captionedItems<Item extends SceneLayer>(items: Item[], selection: readonly Item[]) {
  const included = new Set(selection);
  for (const [caption, photo] of captionPhotos(items))
    if (photo && included.has(photo)) included.add(caption);
  return items.filter(entry => included.has(entry));
}

export function visibleCaptionItems<Item extends SceneLayer>(items: Item[], hidden: (item: Item) => boolean | undefined) {
  const photos = captionPhotos(items);
  return photos.size ? items.filter(entry => {
    const photo = photos.get(entry);
    return !photo || !hidden(photo);
  }) : items;
}

// Item IDs are scoped to a sibling stack. Whole pages may contain copies of
// another page's item IDs, so remap each stack independently.
export function renewCaptionItemIds(items: SceneLayer[], nextId: () => string) {
  const photos = captionPhotos(items);
  for (const entry of items) {
    entry.id = nextId();
    if (entry.children?.length) renewCaptionItemIds(entry.children, nextId);
  }
  for (const [entry, photo] of photos) {
    if (photo && entry.captionAnchor) entry.captionAnchor.photoId = photo.id;
    else delete entry.captionAnchor;
  }
}
