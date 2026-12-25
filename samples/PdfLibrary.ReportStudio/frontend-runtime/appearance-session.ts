import {appearancePanel, appearanceTargets, applyAppearancePaste, copyAppearance, prepareAppearancePaste,
  type CopiedAppearance} from './appearance-clipboard.js';
import {activateFonts} from './fonts.js';
import type {EditableProject} from './project-state.js';
import type {SceneLayer, ScenePage} from './scene-model.js';

type Location = {
  report: EditableProject;
  container: ScenePage | SceneLayer;
  selection: SceneLayer[];
  blocked: boolean;
  revision: number;
};
type Options = {
  current: () => Location | null;
  change: (apply: () => void, message: string) => void;
  feedback: (message: string) => void;
  layerHeight: (entry: SceneLayer) => number;
  refreshParagraph: (entry: SceneLayer) => void;
  present: (state: ReturnType<typeof appearancePanel>) => void;
};

export function appearanceSession(options: Options) {
  let clipboard: CopiedAppearance | null = null;

  function present(entries: readonly SceneLayer[]) {
    options.present(appearancePanel(entries, clipboard));
  }

  function copy() {
    const location = options.current();
    if (!location || location.blocked || location.selection.length !== 1) return false;
    const appearance = copyAppearance(location.selection[0], location.report.fonts);
    if (!appearance) return false;
    clipboard = appearance;
    present(location.selection);
    options.feedback('Appearance copied');
    return true;
  }

  async function apply(initial: Location, targets: SceneLayer[], appearance: CopiedAppearance) {
    const {report, container, revision} = initial;
    const fonts = report.fonts;
    try {
      const plan = await prepareAppearancePaste(appearance, fonts);
      const current = options.current();
      if (!current || current.blocked || current.report !== report || current.container !== container
        || current.revision !== revision || report.fonts !== fonts || clipboard !== appearance) return;
      const selection = appearanceTargets(current.selection, appearance);
      if (selection.length !== targets.length || targets.some(entry => !selection.includes(entry))) return;
      options.change(() => {
        if (plan.fonts !== fonts) {
          report.fonts = plan.fonts;
          activateFonts(plan.fonts);
        }
        for (const target of targets) {
          const style = report.paragraphStyles.find(style => style.id === target.textBlock?.paragraphStyleId);
          if (applyAppearancePaste(target, plan, style, () => options.layerHeight(target)) === 'paragraph')
            options.refreshParagraph(target);
        }
      }, targets.length === 1 ? 'Appearance pasted' : 'Appearance pasted to ' + targets.length + ' objects');
    } catch (error) {
      if (options.current()?.report === report) options.feedback(error instanceof Error ? error.message : String(error));
    }
  }

  function paste() {
    const location = options.current();
    if (!location || location.blocked || !clipboard) return false;
    const targets = appearanceTargets(location.selection, clipboard);
    if (!targets.length) return false;
    void apply(location, targets, clipboard);
    return true;
  }

  return {present, copy, paste};
}
