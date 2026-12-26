import {expandDataSelection, refreshDataText} from './data-text.js';
import {fontChoices, fontFamily, nativeMetrics} from './fonts.js';
import {baselineGridForText} from './page-layout.js';
import type {EditableProject, snapshotProject} from './project-state.js';
import type {Rect, SceneLayer, ScenePage, TextAppearance, TextOffsets} from './scene-model.js';
import {paragraphData, pruneParagraphFields, setStoryStyles, storyStyles, storyText, supportedText, updateStoryText} from './story-editing.js';
import {paintParagraph} from './text-layout.js';
import {applyLineText, editableLine, lineReplacement, type LineReplacement} from './text-replacement.js';
import {styleRange} from './text-styles.js';
import {transformBounds} from './transform-handles.js';

export type LineEdit = {
  node: SVGTextElement;
  text: string;
  size: number;
  font: number;
  replace: (value: string) => LineReplacement | null;
  fontFamily: typeof fontFamily;
  fontMetrics: (font: number) => {ascent: number; descent: number};
  finish: (value: LineReplacement | null) => void;
};
export type PageTextEdit = {
  text: string;
  fonts: [id: string, label: string][];
  color: string;
  x: number;
  y: number;
  valid: (text: string) => boolean;
  edit: (text: string, selection: TextOffsets | null) => void;
  format: (style: TextAppearance | null, selection: TextOffsets) => TextOffsets;
  finish: (apply: boolean) => void;
};
type Snapshot = ReturnType<typeof snapshotProject>;
type Options = {
  current: () => {report: EditableProject; revision: number};
  snapshot: () => Snapshot;
  refreshParagraph: (entry: SceneLayer) => void;
  preview: () => void;
  restore: (before: Snapshot) => void;
  render: () => void;
  change: (apply: () => void, message: string) => void;
  commit: (before: Snapshot, message: string) => void;
  feedback: (message: string) => void;
};

export function refreshCanvasParagraph(report: EditableProject, entry: SceneLayer, owner: ScenePage, height: number) {
  if (!entry.textBlock || entry.textBlock.thread) return;
  refreshDataText(entry.textBlock, report.tables);
  const master = report.masters.find(candidate => candidate.id === owner.masterId);
  paintParagraph(entry, height, null, baselineGridForText(entry, owner, master));
}

export function setCanvasParagraphText(report: EditableProject, entry: SceneLayer, value: string, refresh: () => void,
  selection?: TextOffsets | null, prune = true) {
  const block = entry.textBlock;
  if (!block) return;
  updateStoryText(report, block, value, selection);
  if (!block.thread) {
    refresh();
    entry.name = block.text.slice(0, 100) || 'Paragraph';
  }
  if (prune) pruneParagraphFields(report, block);
}

export function canvasTextEditor(options: Options) {
  function capture() {
    const {report, revision} = options.current();
    return {report, isCurrent() {
      const latest = options.current();
      return latest.report === report && latest.revision === revision;
    }};
  }

  function line(entry: SceneLayer, outer: SVGGElement | undefined): LineEdit | null {
    if (!editableLine(entry)) return null;
    const node = outer?.querySelector('text');
    const command = entry.commands.find(candidate => candidate.op === 'text');
    if (!node || !command || typeof command.text !== 'string') return null;
    const {isCurrent} = capture();
    return {
      node, text: command.text, size: command.values[3], font: command.values[0],
      replace: value => lineReplacement(command, value),
      fontFamily, fontMetrics: nativeMetrics,
      finish(replacement) {
        if (!isCurrent()) return;
        if (replacement && replacement.text !== command.text)
          options.change(() => applyLineText(entry, command, replacement), 'Text updated on the page');
        else options.render();
      }
    };
  }

  function paragraph(entry: SceneLayer, outer: SVGGElement | undefined, local: Rect | null): PageTextEdit | null {
    const block = entry.textBlock;
    if (!block || entry.locked) return null;
    if (block.binding) {
      options.feedback('This paragraph is linked to figure data. Detach it in Properties to edit the copy.');
      return null;
    }
    const matrix = outer?.getScreenCTM();
    if (!matrix || !local) return null;
    const {report, isCurrent} = capture();
    const before = options.snapshot();
    const original = storyText(report, block), styles = JSON.stringify(storyStyles(report, block));
    const box = transformBounds(local, matrix);
    const refresh = () => options.refreshParagraph(entry);
    return {
      text: original, fonts: fontChoices(), color: '#' + (block.color ?? 0).toString(16).padStart(6, '0'),
      x: box.x, y: box.y + Math.min(42 * Math.hypot(matrix.c, matrix.d), box.height),
      valid: supportedText,
      edit(value, selection) {
        if (!isCurrent()) return;
        setCanvasParagraphText(report, entry, value, refresh, selection, false);
        options.preview();
      },
      format(style, selection) {
        if (!isCurrent()) return selection;
        const data = paragraphData(report, block);
        const {start, end} = data ? expandDataSelection(data, selection.start, selection.end) : selection;
        setStoryStyles(report, block, styleRange(storyStyles(report, block), start, end, style));
        refresh();
        options.preview();
        return {start, end};
      },
      finish(apply) {
        if (!isCurrent()) return;
        if (apply && (storyText(report, block) !== original || JSON.stringify(storyStyles(report, block)) !== styles)) {
          pruneParagraphFields(report, block);
          options.commit(before, 'Text updated on the page');
        } else options.restore(before);
      }
    };
  }

  return {line, paragraph};
}
