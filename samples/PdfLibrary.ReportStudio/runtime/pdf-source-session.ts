import {stageLayerStack} from './graphic-authoring.js';
import {validGraphicGraph} from './graphics.js';
import {normalizePaintColor} from './paint-colors.js';
import {mergePdfPhotoLibrary, recoverPdfPhotos, recoverPdfText, recoverPdfVectors} from './pdf-artwork.js';
import {createTracingPage, type PdfReferenceCommand, type PdfReferences} from './pdf-references.js';
import type {printProof} from './print-proof.js';
import type {EditableProject, snapshotProject} from './project-state.js';
import type {ProofPlacements} from './proof-model.js';
import {parseColor} from './scene.js';
import type {SceneLayer, ScenePage} from './scene-model.js';
import {editableLine} from './text-replacement.js';
import {defaultStroke, vectorCommands} from './vectors.js';

type SourceLocation = {
  report: EditableProject;
  id: string;
  page: ScenePage;
  pageIndex: number;
  inDefinition: boolean;
  inGroup: boolean;
};
type SourceOptions = {
  current: () => SourceLocation | null;
  references: PdfReferences;
  openFile: ReturnType<typeof printProof>['openFile'];
  change: (apply: () => void, message: string) => void;
  selectGroup: (entry: SceneLayer) => void;
  useSelectTool: () => void;
  showTracingPage: (index: number) => void;
  presentReference: () => void;
  feedback: (message: string) => void;
};
type ColorTarget = {
  report: EditableProject;
  container: ScenePage | SceneLayer;
  page: ScenePage;
  entries: SceneLayer[];
};
type ReferenceTools = {
  references: PdfReferences;
  current: () => ColorTarget | null;
  openSource: ReturnType<typeof pdfSourceSession>;
  layerHeight: (entry: SceneLayer) => number;
  paragraphColor: (entry: SceneLayer, value: number) => void;
  change: SourceOptions['change'];
  presentReference: () => void;
  sample: (request: {url: string; apply?: (value: string) => boolean}) => void;
  focusCanvas: () => void;
  feedback: SourceOptions['feedback'];
};

export function pdfSourceSession(options: SourceOptions) {
  function placeGroup({page, report}: SourceLocation, {group, message}: ReturnType<typeof recoverPdfText>,
    kind: 'text' | 'photos' | 'shapes', library?: ReturnType<typeof mergePdfPhotoLibrary>) {
    const replacement = [...page.items];
    const firstArt = kind === 'shapes' ? replacement.findIndex(entry => entry.kind !== 'paper') : -1;
    replacement.splice(firstArt === -1 ? replacement.length : firstArt, 0, group);
    if (!validGraphicGraph(stageLayerStack(report.pages, page, replacement, []), report.masters, report.graphics))
      throw Error('Imported ' + kind + ' would exceed the drawing limit.');
    options.change(() => {
      if (library) Object.assign(report, library);
      page.items = replacement;
      options.selectGroup(group);
    }, message);
    options.useSelectTool();
  }

  return (file: File, sourceIndex?: number) => {
    const source = options.current();
    if (!source || source.inDefinition || !source.report.pages[source.pageIndex]?.id)
      return options.openFile(file, {}, sourceIndex);
    const destination = source.report.pages[source.pageIndex].id;
    const project = source.id;

    function locate(allowGroup = false) {
      const current = options.current();
      return current?.id === project && !current.inDefinition && (allowGroup || !current.inGroup)
        && current.page.id === destination ? current : null;
    }

    function requireDestination(kind: 'text' | 'shapes' | 'reference') {
      const current = locate(kind === 'reference');
      if (!current) throw Error(kind === 'reference' ? 'Return to the destination page before adding its PDF reference.'
        : 'Return to the destination page before importing PDF ' + kind + '.');
      return current;
    }

    const placements: ProofPlacements = {
      placeReference(reference) {
        const {report, pageIndex} = requireDestination('reference');
        if (!reference.addPage) {
          options.references.replace(destination, file, reference);
          options.presentReference();
          options.feedback('PDF reference placed');
          return;
        }
        const page = createTracingPage(reference, report.pages.length);
        options.references.replace(page.id, file, reference);
        const index = pageIndex + 1;
        options.change(() => {
          report.pages.splice(index, 0, page);
          options.showTracingPage(index);
        }, 'Tracing page added');
      }
    };
    if (!source.inGroup) {
      placements.placeText = (text, pageNumber) => {
        const current = requireDestination('text');
        placeGroup(current, recoverPdfText(current.page, text, pageNumber), 'text');
      };
      placements.placePhotos = async (pdfjs, pdfPage, pageNumber, work) => {
        const current = locate();
        if (!current) return;
        const {report, page} = current, {width, height} = page;
        const isCurrent = () => {
          const latest = locate();
          return work.isCurrent() && latest?.report === report && latest.page === page
            && page.width === width && page.height === height;
        };
        const imported = await recoverPdfPhotos({width, height}, report, pdfjs, pdfPage, pageNumber, {...work, isCurrent});
        if (!imported || !isCurrent()) return;
        placeGroup(current, imported, 'photos', mergePdfPhotoLibrary(report, imported));
      };
      placements.placeVectors = (vectors, pageNumber) => {
        const current = requireDestination('shapes');
        placeGroup(current, recoverPdfVectors(current.page, vectors, pageNumber), 'shapes');
      };
    }
    return options.openFile(file, placements, sourceIndex);
  };
}

export function prunePdfReferences(references: PdfReferences, current: EditableProject,
  undo: readonly ReturnType<typeof snapshotProject>[]) {
  if (!references.size) return;
  const live = new Set(current.pages.map(page => page.id));
  for (const {scene: previous} of undo) for (const page of previous.pages) live.add(page.id);
  references.retain(live);
}

export function pdfReferenceTools(options: ReferenceTools) {
  function canApply(entry: SceneLayer) {
    return !entry.locked && (entry.textBlock || (entry.vector && !entry.vector.gradient)
      || (editableLine(entry) && entry.commands.some(command => command.op === 'rgb')));
  }

  function applyColor(entry: SceneLayer, color: string) {
    if (entry.textBlock) options.paragraphColor(entry, Number.parseInt(color.slice(1), 16));
    else if (entry.vector) {
      const vector = entry.vector;
      if (vector.closed && !vector.noFill) vector.color = color;
      else {
        vector.stroke ??= defaultStroke(vector.color, vector.closed);
        vector.stroke.color = color;
      }
      entry.commands = vectorCommands(vector, options.layerHeight(entry));
    } else {
      for (const command of entry.commands) if (command.op === 'rgb') command.values = parseColor(color);
    }
  }

  return (command: PdfReferenceCommand) => {
    const target = options.current(), id = target?.page.id;
    const reference = options.references.get(id);
    if (!target || !id || !reference) return;
    switch (command.type) {
      case 'open-source':
        void options.openSource(reference.file, reference.index).catch(error =>
          options.feedback(error instanceof Error ? error.message : String(error)));
        return;
      case 'sample-color': {
        const {entries} = target;
        const apply = entries.length && entries.every(canApply) ? (value: string) => {
          const color = normalizePaintColor(value);
          const latest = options.current();
          if (!color || latest?.report !== target.report || latest.container !== target.container
            || options.references.get(id) !== reference || latest.entries.length !== entries.length
            || entries.some(entry => !latest.entries.includes(entry) || !canApply(entry))) return false;
          options.change(() => {
            for (const entry of entries) applyColor(entry, color);
          }, 'Reference color applied');
          return true;
        } : undefined;
        options.sample({url: reference.url, apply});
        return;
      }
      case 'remove':
        options.references.remove(id);
        options.focusCanvas();
        break;
      case 'toggle':
        reference.shown = !reference.shown;
        break;
      case 'opacity':
        if (Number.isFinite(command.value)) reference.opacity = Math.max(10, Math.min(90, command.value));
        break;
    }
    options.presentReference();
  };
}
