import {resolveDataText} from './data-text.js';
import {findDocuments, type SearchDocument, type SearchMatch, type SearchTarget} from './find-text.js';
import type {EditableProject} from './project-state.js';
import type {SceneLayer, ScenePage} from './scene-model.js';
import {storySpan} from './text-layout.js';
import {editableLine, planTextReplacement} from './text-replacement.js';

export type SearchRequest = {
  toggle: boolean;
  documents: () => SearchDocument[];
  reveal: (match: SearchMatch) => boolean;
  clear: () => void;
  replace: (matches: SearchMatch[], value: string) => number;
};
type Location = {report: EditableProject; revision: number};
type Options = {
  current: () => Location | null;
  reveal: (target: SearchTarget, match: SearchMatch) => boolean;
  clear: () => void;
  change: (apply: () => void, message: string) => void;
  refreshParagraph: (entry: SceneLayer, owner: ScenePage) => void;
  show: (request: SearchRequest) => void;
};

export function findSession(options: Options) {
  return (toggle = false) => {
    let source: (Location & {documents: ReadonlySet<SearchDocument>}) | null = null;

    function current(matches: readonly SearchMatch[]) {
      const latest = options.current(), snapshot = source;
      if (!latest || !snapshot || snapshot.report !== latest.report || snapshot.revision !== latest.revision
        || !matches.every(match => snapshot.documents.has(match.document))) return null;
      return latest.report;
    }

    options.show({
      toggle,
      documents() {
        const latest = options.current();
        if (!latest) {source = null; return [];}
        const {report} = latest;
        const documents = findDocuments(report, {
          resolveLinked: (data, literals) => resolveDataText(data, report.tables, literals), editableLine, spanFor: storySpan
        });
        source = {...latest, documents: new Set(documents)};
        return documents;
      },
      reveal(match) {
        return Boolean(current([match])) && options.reveal(match.target, match);
      },
      clear: options.clear,
      replace(matches, replacement) {
        const report = current(matches);
        if (!report) throw Error('The search results changed. Run Find again before replacing text.');
        const plan = planTextReplacement(report, matches, replacement);
        if (plan.count) options.change(() => {
          for (const {entry, owner} of plan.apply()) options.refreshParagraph(entry, owner);
        }, plan.count === 1 ? 'Text replaced' : plan.count + ' matches replaced');
        return plan.count;
      }
    });
  };
}
