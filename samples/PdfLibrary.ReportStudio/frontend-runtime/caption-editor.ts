import {stageLayerStack} from './graphic-authoring.js';
import {validGraphicGraph} from './graphics.js';
import {masterPlacement} from './layer-order.js';
import {canAnchorCaption, canCaptionPhoto, captionPhotos, maxCaptionGap} from './photo-captions.js';
import type {EditableProject} from './project-state.js';
import {newItem} from './scene.js';
import type {CaptionAnchor, SceneLayer, ScenePage} from './scene-model.js';

type Position = CaptionAnchor['position'];
export type CaptionPanel =
  | {kind: 'add'; photoId: string; captionId?: undefined}
  | {kind: 'attach' | 'select'; photoId: string; captionId: string}
  | {kind: 'caption'; photoId: string; captionId: string; photoName: string; position: Position; gap: number; maxGap: number};
export type CaptionEdit = {kind: 'add' | 'attach' | 'select' | 'selectPhoto' | 'detach'}
  | {kind: 'position'; value: Position} | {kind: 'gap'; value: number};
export type CaptionCommand = {photoId: string; captionId?: string; edit: CaptionEdit};
type Location = {
  report: EditableProject;
  owner: ScenePage;
  items: SceneLayer[];
  selection: SceneLayer[];
  trail: readonly string[];
  master: boolean;
  blocked: boolean;
};
type Options = {
  current: () => Location | null;
  choose: (id: string) => void;
  select: (id: string) => void;
  focusCaption: (id: string) => void;
  change: (apply: () => void, message: string) => void;
  feedback: (message: string) => void;
};

function captionPanel({items, selection: entries}: Location): CaptionPanel | null {
  const photos = captionPhotos(items);
  const [first] = entries;
  if (entries.length === 1 && first.captionAnchor) {
    const photo = photos.get(first);
    return photo && !first.locked ? {kind: 'caption', captionId: first.id, photoId: photo.id,
      photoName: photo.name, position: first.captionAnchor.position, gap: first.captionAnchor.gap, maxGap: maxCaptionGap} : null;
  }
  const photo = entries.find(canCaptionPhoto);
  if (!photo) return null;
  const caption = items.find(entry => photos.get(entry) === photo);
  if (entries.length === 1) return caption ? {kind: 'select', photoId: photo.id, captionId: caption.id}
    : photo.locked ? null : {kind: 'add', photoId: photo.id};
  if (entries.length !== 2 || photo.locked || caption) return null;
  const text = entries.find(entry => entry !== photo);
  return text && canAnchorCaption(text) && !text.locked && !text.captionAnchor
    ? {kind: 'attach', photoId: photo.id, captionId: text.id} : null;
}

export function captionEditor(options: Options) {
  function state() {
    const location = options.current();
    return location && !location.blocked ? captionPanel(location) : null;
  }

  function attach(location: Location, photoId: string, captionId?: string) {
    const {report, owner, items, trail, master} = location;
    const photo = items.find(item => item.id === photoId);
    if (!photo || photo.locked) return;
    const caption: SceneLayer | undefined = captionId ? items.find(item => item.id === captionId)
      : {...newItem('paragraph', 'Photo caption', []), textBlock: {text: 'Photo caption', x: 0, baseline: 0,
        width: 100, height: 40, size: 10, leading: 13, font: 0, color: 0x192940}};
    const block = caption?.textBlock;
    if (!caption || !block || caption.locked) return;
    if (!captionId) {
      const next = [...items, caption];
      const staged = <Page extends ScenePage>(owners: readonly Page[]) => stageLayerStack(owners, owner, next, trail);
      if (!validGraphicGraph(staged(report.pages), staged(report.masters), staged(report.graphics))) {
        options.feedback('Adding a caption would exceed the report drawing limit.');
        return;
      }
    }
    options.change(() => {
      caption.captionAnchor = {photoId, gap: 6, position: 'below'};
      delete block.alignToBaselineGrid;
      if (master) caption.masterLayer = masterPlacement(photo);
      if (!captionId) items.splice(items.indexOf(photo) + 1, 0, caption);
      options.select(caption.id);
    }, 'Caption attached');
    if (!captionId) options.focusCaption(caption.id);
  }

  function edit({photoId, captionId, edit}: CaptionCommand) {
    const location = options.current();
    if (!location || location.blocked) return;
    const panel = captionPanel(location);
    if (!panel || panel.photoId !== photoId || panel.captionId !== captionId) return;
    if (panel.kind === 'select' && edit.kind === 'select') options.choose(panel.captionId);
    else if (panel.kind === 'caption' && edit.kind === 'selectPhoto') options.choose(photoId);
    else if ((panel.kind === 'add' || panel.kind === 'attach') && edit.kind === panel.kind) attach(location, photoId, captionId);
    else if (panel.kind === 'caption') {
      const caption = location.items.find(item => item.id === panel.captionId);
      const anchor = caption?.captionAnchor;
      if (!caption || !anchor) return;
      if (edit.kind === 'detach') options.change(() => {delete caption.captionAnchor;}, 'Caption detached');
      else if (edit.kind === 'position' && (edit.value === 'above' || edit.value === 'below'))
        options.change(() => {anchor.position = edit.value;}, 'Caption placement updated');
      else if (edit.kind === 'gap' && Number.isFinite(edit.value) && edit.value >= 0 && edit.value <= maxCaptionGap)
        options.change(() => {anchor.gap = Number(edit.value.toFixed(6));}, 'Caption gap updated');
    }
  }

  return {state, edit};
}
