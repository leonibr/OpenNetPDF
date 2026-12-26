import {availablePhotoCharacters, photoCatalog, photoDimensions, photoName, photoUrl, readPhoto,
  replacePhotoUses, samplePhotos, withinImageBudget} from './photo-assets.js';
import type {LibraryAsset, PhotoCommand, PhotoItem, PhotoSize, PhotoUse, UploadedPhoto} from './photo-model.js';
import type {EditableProject} from './project-state.js';
import type {SceneLayer, ScenePage} from './scene-model.js';
import {cmd, newItem} from './scene.js';

type PlacePhoto = UploadedPhoto | (LibraryAsset & PhotoSize);
type Attachment = {entry: PhotoItem; command: PhotoCommand};
type EditingLocation = {
  report: EditableProject; container: ScenePage | SceneLayer; layers: SceneLayer[]; height: number;
};
type PhotoLibraryControls = {
  location: () => EditingLocation;
  change: (edit: () => void, message: string, options?: {refreshDerived: boolean}) => void;
  select: (entry: SceneLayer) => void;
  finishPlacement: () => void;
  locate: (usage: PhotoUse) => void;
};

export type ImageLibraryRequest = {
  replacement: boolean;
  catalog: () => LibraryAsset[];
  dimensions: (url: string) => Promise<PhotoSize>;
  prepare: (file: File, print: boolean, replacing?: string) => Promise<UploadedPhoto>;
  place: (photo: PlacePhoto) => void;
  add: (photo: UploadedPhoto) => string;
  relink: (key: string, photo: UploadedPhoto) => string;
  rename: (key: string, name: string) => void;
  remove: (key: string) => void;
  locate: (usage: PhotoUse) => void;
};

const round = (value: number) => Number(value.toFixed(6));

function nextPhotoKey() {
  return 'upload-' + crypto.randomUUID();
}

function checkImageBudget(report: EditableProject, data: string, key: string) {
  if (!withinImageBudget({...report.images, [key]: data}))
    throw Error('The project image budget is full. Remove an unused project image to make room.');
}

function saveImage(report: EditableProject, photo: UploadedPhoto, key: string) {
  report.images[key] = photo.data;
  report.imageNames[key] = photo.name;
}

function checkSize({width, height}: PhotoSize) {
  if (!Number.isFinite(width) || !Number.isFinite(height) || width <= 0 || height <= 0)
    throw Error('The photo could not be opened.');
}

function placeNewPhoto(photo: PlacePhoto, key: string, height: number) {
  const fit = Math.min(250 / photo.width, 350 / photo.height);
  const width = round(photo.width * fit), depth = round(photo.height * fit);
  return newItem('image', photo.name, [cmd('image', [48, round(height - 60 - depth), width, depth], key)]);
}

function preparePhotoReplacements(uses: Attachment[], key: string, photo: PhotoSize) {
  const entries = new Map<PhotoItem, PhotoItem>();
  const attachments: Attachment[] = [];
  for (const {entry, command} of uses) {
    let draft = entries.get(entry);
    if (!draft) {
      draft = {...entry, commands: structuredClone(entry.commands), crop: structuredClone(entry.crop)};
      entries.set(entry, draft);
    }
    const index = entry.commands.indexOf(command);
    if (index < 0) throw Error('The photo frame changed. Reopen the image library.');
    attachments.push({entry: draft, command: draft.commands[index]});
  }
  replacePhotoUses(attachments, key, photo.width, photo.height);
  return () => {
    for (const [entry, draft] of entries) {
      entry.commands = draft.commands;
      if (draft.crop) entry.crop = draft.crop;
    }
  };
}

export function openImageLibrary({location, change, select, finishPlacement, locate}: PhotoLibraryControls,
  command?: PhotoCommand): ImageLibraryRequest {
  const {report, container, layers} = location();
  const entry = command && layers.find(candidate => candidate.commands.includes(command));
  const replacement = entry && command ? {entry, command, source: command.text} : null;
  function current() {
    const live = location();
    if (live.report !== report) throw Error('The report changed. Reopen the image library.');
    return live;
  }
  return {
    replacement: !!replacement,
    catalog: () => photoCatalog(report),
    dimensions: photoDimensions,
    prepare(file, print, replacing) {
      current();
      const budget = print ? availablePhotoCharacters(report.images, replacing) : undefined;
      return readPhoto(file, {print, budget});
    },
    place(photo) {
      const live = current();
      if (live.container !== container) throw Error('The editing location changed. Reopen the image library.');
      if (replacement && (!live.layers.includes(replacement.entry) || replacement.entry.locked
          || !replacement.entry.commands.includes(replacement.command) || replacement.command.text !== replacement.source))
        throw Error('The photo frame changed. Reopen Replace photo.');
      checkSize(photo);
      let key: string;
      if ('data' in photo) {
        key = nextPhotoKey();
        checkImageBudget(report, photo.data, key);
      } else {
        key = photo.key;
        if ((!Object.hasOwn(report.images, key) && !Object.hasOwn(samplePhotos, key))
            || photoUrl(report.images, key) !== photo.url) throw Error('The image source changed. Reopen the image library.');
      }
      const added = replacement ? null : placeNewPhoto(photo, key, live.height);
      const apply = replacement ? preparePhotoReplacements([replacement], key, photo) : undefined;
      change(() => {
        if ('data' in photo) saveImage(report, photo, key);
        if (replacement) {
          apply?.();
          replacement.entry.name = photo.name;
        } else if (added) {
          live.layers.push(added);
          select(added);
        }
      }, replacement ? 'Photo replaced' : 'Photo placed');
      finishPlacement();
    },
    add(photo) {
      current();
      const key = nextPhotoKey();
      checkImageBudget(report, photo.data, key);
      change(() => saveImage(report, photo, key), 'Photo added to the library', {refreshDerived: false});
      return key;
    },
    relink(previous, photo) {
      current();
      const source = photoCatalog(report).find(asset => asset.key === previous);
      if (!source) throw Error('The image source is no longer available.');
      checkSize(photo);
      const key = source.sample ? nextPhotoKey() : previous;
      checkImageBudget(report, photo.data, key);
      const apply = preparePhotoReplacements(source.uses, key, photo);
      change(() => {
        saveImage(report, photo, key);
        apply();
      }, 'Image source replaced');
      return key;
    },
    rename(key, candidate) {
      current();
      const name = photoName(candidate);
      if (!name) throw Error('Enter an image name.');
      if (!Object.hasOwn(report.images, key)) throw Error('Only project images can be renamed.');
      if (report.imageNames[key] !== name)
        change(() => { report.imageNames[key] = name; }, 'Library image renamed', {refreshDerived: false});
    },
    remove(key) {
      current();
      const asset = photoCatalog(report).find(item => item.key === key);
      if (!asset || asset.sample || asset.uses.length || asset.recordUses.length)
        throw Error('Only unused project images can be removed.');
      change(() => {
        delete report.images[key];
        delete report.imageNames[key];
        if (report.templateImageAssets) report.templateImageAssets = report.templateImageAssets.filter(asset => asset !== key);
      }, 'Unused image removed', {refreshDerived: false});
    },
    locate(usage) {
      current();
      locate(usage);
    }
  };
}
