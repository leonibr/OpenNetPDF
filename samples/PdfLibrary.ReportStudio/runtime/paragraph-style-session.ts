import {builtInCount, fontChoices, fontFamily} from './fonts.js';
import {walkItems} from './graphics.js';
import {assignParagraphStyle, defaultParagraphStyles, maxParagraphStyles, paragraphAppearance, synchronizeParagraph,
  uniqueStyleName, validParagraphProperties, type ParagraphStyle} from './paragraph-styles.js';
import type {EditableProject} from './project-state.js';
import type {SceneLayer, ScenePage} from './scene-model.js';

export type StyleProperty = Exclude<keyof ParagraphStyle, 'id'>;
export type StyleLibrary = {styles: (ParagraphStyle & {family: string})[]; fonts: ReturnType<typeof fontChoices>};
export type StyleLibraryRequest = {
  id: string | null;
  focusName: boolean;
  read: () => StyleLibrary;
  select: (id: string | null) => void;
  usage: (id: string) => number;
  create: () => string | undefined;
  edit: <Key extends StyleProperty>(id: string, property: Key, value: ParagraphStyle[Key]) => string | null;
  remove: (id: string) => string | null;
};
type Options = {
  current: () => EditableProject | undefined;
  change: (apply: () => void, message: string) => void;
  refreshParagraph: (entry: SceneLayer, owner?: ScenePage) => void;
  show: (request: StyleLibraryRequest) => void;
};

const expired = 'The project changed. Reopen Paragraph styles.';

function* styledParagraphs(report: EditableProject, id: string) {
  for (const owner of [...report.pages, ...report.masters, ...report.graphics]) {
    for (const entry of walkItems(owner.items)) {
      const block = entry.textBlock;
      if (block?.paragraphStyleId === id) yield {owner, entry, block};
    }
  }
}

export function paragraphStyleSession(options: Options) {
  let activeId: string | null = null;

  function create(report: EditableProject, entry?: SceneLayer) {
    if (report.paragraphStyles.length >= maxParagraphStyles) return;
    const block = entry?.textBlock;
    const name = uniqueStyleName(report.paragraphStyles, 'Paragraph style');
    const style = {id: crypto.randomUUID(), name, ...paragraphAppearance(block ?? defaultParagraphStyles()[0])};
    options.change(() => {
      report.paragraphStyles.push(style);
      if (block) assignParagraphStyle(block, style);
    }, 'Paragraph style created');
    return style.id;
  }

  function open(id = activeId, focusName = false) {
    const report = options.current();
    if (!report) return;
    const isCurrent = () => options.current() === report;
    const find = (styleId: string) => report.paragraphStyles.find(style => style.id === styleId);
    options.show({
      id, focusName,
      read: () => ({
        styles: report.paragraphStyles.map(style => ({...style, family: fontFamily(style.font)})),
        fonts: fontChoices()
      }),
      select(styleId) { if (isCurrent()) activeId = styleId; },
      usage: styleId => [...styledParagraphs(report, styleId)].length,
      create: () => isCurrent() ? create(report) : undefined,
      edit(styleId, property, value) {
        if (!isCurrent()) return expired;
        const style = find(styleId);
        if (!style) return 'This paragraph style is no longer available.';
        if (style[property] === value) return null;
        if (property === 'name') {
          if (typeof value !== 'string' || !value.trim() || value.length > 60
            || report.paragraphStyles.some(item => item !== style && item.name.toLowerCase() === value.toLowerCase()))
            return 'Enter a unique style name.';
        } else if (!validParagraphProperties({[property]: value}, builtInCount + report.fonts.length, true)) {
          return 'Enter a valid paragraph style value.';
        }
        options.change(() => {
          style[property] = value;
          if (property !== 'name') {
            for (const {entry, owner, block} of styledParagraphs(report, style.id))
              if (synchronizeParagraph(block, style)) options.refreshParagraph(entry, owner);
          }
        }, property === 'name' ? 'Paragraph style renamed' : 'Paragraph style updated');
        return null;
      },
      remove(styleId) {
        if (!isCurrent()) return expired;
        if (!find(styleId)) return 'This paragraph style is no longer available.';
        options.change(() => {
          for (const {block} of styledParagraphs(report, styleId)) assignParagraphStyle(block, null);
          report.paragraphStyles = report.paragraphStyles.filter(item => item.id !== styleId);
        }, 'Paragraph style deleted');
        return null;
      }
    });
  }

  function createFrom(entry: SceneLayer) {
    const report = options.current();
    if (!report || entry.locked || !entry.textBlock) return;
    const id = create(report, entry);
    if (id) open(id, true);
  }

  function applyToSelection(entries: readonly SceneLayer[], styleId: string) {
    const style = options.current()?.paragraphStyles.find(candidate => candidate.id === styleId);
    if (!style || !entries.length || entries.some(entry => !entry.textBlock || entry.locked)) return;
    options.change(() => {
      for (const entry of entries)
        if (entry.textBlock && assignParagraphStyle(entry.textBlock, style)) options.refreshParagraph(entry);
    }, 'Paragraph style applied to selection');
  }

  return {open, createFrom, applyToSelection, reset: () => {activeId = null;}};
}
