import {layerHidden} from './layer-visibility.js';
import {emptyPage} from './page-authoring.js';
import type {EditableProject} from './project-state.js';
import type {SceneLayer, ScenePage, TableFrame, TextBlock} from './scene-model.js';
import {continueTextStory, lastTextFrame, planStorySplit, planTextLink} from './story-editing.js';
import {planTableContinuation} from './table-frame-inspector.js';
import {maxReportPages} from './template-pagination.js';
import {storyFrames} from './text-layout.js';

type Frame = {entry: SceneLayer & {textBlock: TextBlock}; owner: ScenePage};
type FlowOptions = {
  current: () => {report: EditableProject; index: number; owner: ScenePage; inDefinition: boolean};
  useSelectTool: () => void;
  change: (apply: () => void, message: string) => void;
  showLinks: () => void;
  refreshParagraph: (entry: SceneLayer, owner: ScenePage) => void;
  selectPage: (index: number, entry: SceneLayer) => void;
  select: (entry: SceneLayer) => void;
  selectLinked: (entry: SceneLayer) => void;
  activatePage: (index: number) => void;
  showLayers: () => void;
  selectWithinGroups: (trail: string[], entry: SceneLayer) => void;
  feedback: (message: string) => void;
};

function visibleTrail(report: EditableProject, items: readonly SceneLayer[], target: SceneLayer,
  trail: string[] = []): string[] | null {
  for (const entry of items) {
    if (entry === target) return trail;
    if (entry.children && !entry.locked && !layerHidden(entry, report.tables)) {
      const found = visibleTrail(report, entry.children, target, [...trail, entry.id]);
      if (found) return found;
    }
  }
  return null;
}

function hasTextFrame(entry: SceneLayer): entry is Frame['entry'] {
  return Boolean(entry.textBlock);
}

function hasTableFrame(entry: SceneLayer): entry is SceneLayer & {tableFrame: TableFrame} {
  return Boolean(entry.tableFrame);
}

export function editorFlow(options: FlowOptions) {
  const {current, change, feedback} = options;
  let pending: Frame | null = null;

  function reveal(index: number, target: SceneLayer) {
    const {report} = current();
    const page = report.pages[index];
    if (!page) return;
    const trail = visibleTrail(report, page.items, target);
    if (trail?.length) options.showLayers();
    options.activatePage(index);
    if (!trail) return;
    if (trail.length) options.selectWithinGroups(trail, target);
    else options.select(target);
  }

  function start(entry: SceneLayer) {
    const {report, owner, inDefinition} = current();
    if (inDefinition || !lastTextFrame(report, entry)) return;
    options.useSelectTool();
    pending = {entry, owner};
    feedback('Select an independent text frame on this or another page. Escape cancels.');
    options.showLinks();
  }

  function cancel() {
    pending = null;
    options.showLinks();
    feedback('Linking cancelled');
  }

  function link(target: SceneLayer | undefined, targetPage: ScenePage) {
    if (!pending) return false;
    const {report, inDefinition} = current();
    const link = !inDefinition && planTextLink(report, pending, target, targetPage);
    const apply = link && link.apply;
    if (!target || !apply) {
      feedback((link && link.issue) || 'Choose an unlocked, independent frame with plain text. Escape cancels.');
      return true;
    }
    change(() => {
      apply();
      options.selectLinked(target);
    }, 'Text frames linked');
    return true;
  }

  function step(entry: SceneLayer, action: 'previous' | 'next' | 'split' | 'link') {
    const {report, owner, index, inDefinition} = current();
    if (!hasTextFrame(entry) || inDefinition || entry.locked || entry.captionAnchor || entry.textBlock.binding) return;
    const block = entry.textBlock;
    if (action === 'link') {
      if (pending) cancel();
      else start(entry);
      return;
    }
    if (action === 'split') {
      const split = planStorySplit(report, entry);
      if (split) change(() => {
        for (const frame of split.apply()) options.refreshParagraph(frame.entry, frame.owner);
      }, 'Story split after the selected frame');
      return;
    }

    const frames = storyFrames(report, block.thread);
    const position = frames.findIndex(frame => frame.entry === entry);
    const adjacent = position < 0 ? undefined : frames[position + (action === 'next' ? 1 : -1)];
    if (adjacent) {
      reveal(report.pages.findIndex(page => page === adjacent.owner), adjacent.entry);
      return;
    }
    if (action === 'previous') return;
    const next = report.pages[index + 1];
    if (!next && report.pages.length >= maxReportPages) {
      feedback('The report already has ' + maxReportPages + ' pages.');
      return;
    }
    change(() => {
      const destination = next ?? emptyPage(owner, 'Continued');
      if (!next) report.pages.push(destination);
      const continuation = continueTextStory(report, entry, owner, destination);
      destination.items.push(continuation);
      options.selectPage(index + 1, continuation);
    }, 'Text linked to a frame on the next page');
  }

  function nextTable(entry: SceneLayer) {
    const {report, index, inDefinition} = current();
    if (inDefinition || entry.locked || !hasTableFrame(entry)) return;
    const plan = planTableContinuation(report, index, entry);
    if (!plan) return;
    if (plan.type === 'reveal') reveal(plan.index, plan.item);
    else if (plan.type === 'limit') feedback('The report already has ' + maxReportPages + ' pages.');
    else change(() => {
      plan.apply();
      options.selectPage(plan.index, plan.item);
    }, 'Table linked to a repeating-header frame');
  }

  return {get pending() { return pending; }, clear: () => { pending = null; }, reveal, start, cancel, link, step, nextTable};
}
