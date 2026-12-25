import {artworkForPaste, pasteScopeIssue, prepareArtworkFonts, prepareArtworkPaste} from './artwork-copy.js';
import {activateFonts, prepareFonts} from './fonts.js';
import {stageLayerStack} from './graphic-authoring.js';
import {validGraphicGraph} from './graphics.js';
import type {EditableProject} from './project-state.js';
import type {Point, SceneLayer, ScenePage} from './scene-model.js';

type Location = {
  report: EditableProject;
  projectId: string;
  owner: ScenePage;
  container: ScenePage | SceneLayer;
  layers: SceneLayer[];
  trail: readonly string[];
  scope: Parameters<typeof pasteScopeIssue>[1];
};

type Options = {
  current: () => Location | null;
  change: (apply: () => void, message: string) => void;
  select: (ids: string[]) => void;
  feedback: (message: string) => void;
};

type Paste = {
  source?: ReturnType<typeof artworkForPaste>;
  sourceProject?: string;
  offsets?: readonly Point[];
  message?: string;
  isCurrent?: () => boolean;
};

export function artworkPaste(options: Options) {
  return async (items: readonly SceneLayer[], {source, sourceProject, offsets = [{x: 12, y: 12}],
    message = 'Objects added', isCurrent}: Paste = {}) => {
    const initial = options.current();
    if (!initial || !items.length) return false;
    const {report, owner, container, projectId, scope} = initial;
    const issue = pasteScopeIssue(items, scope);
    if (issue) {
      options.feedback(issue);
      return false;
    }
    try {
      const resources = source ?? artworkForPaste(items, report);
      const originalFonts = report.fonts;
      const fonts = prepareArtworkFonts(items, resources, originalFonts);
      if (fonts.fonts.length !== originalFonts.length) await prepareFonts(fonts.fonts);
      const latest = options.current();
      if (!latest || latest.report !== report || latest.owner !== owner || latest.container !== container
        || latest.projectId !== projectId || (isCurrent && !isCurrent())) return false;
      if (report.fonts !== originalFonts) throw Error('The project fonts changed. Paste the objects again.');

      const {added, copies, ...resourcesToApply} = prepareArtworkPaste(items, resources, report, fonts,
        projectId === (sourceProject ?? projectId), offsets);
      const next = [...latest.layers, ...added];
      const append = <Page extends ScenePage>(pages: readonly Page[]) => stageLayerStack(pages, owner, next, latest.trail);
      if (!validGraphicGraph(append(report.pages), append(report.masters), [...append(report.graphics), ...copies]))
        throw Error('Pasting would create a cyclic graphic or exceed the drawing limit.');

      options.change(() => {
        Object.assign(report, resourcesToApply);
        activateFonts(report.fonts);
        report.graphics.push(...copies);
        latest.layers.push(...added);
        options.select(added.map(entry => entry.id));
      }, message);
      return true;
    } catch (error) {
      options.feedback(error instanceof Error ? error.message : String(error));
      return false;
    }
  };
}
