import {prepareFonts} from './fonts.js';
import {validGraphicGraph} from './graphics.js';
import {importReportPages} from './page-import.js';
import {initializeProject, type EditableProject} from './project-state.js';
import {readProjectFile, validScene, type ProjectFileInput} from './project-validation.js';

export type PageImportRequest = {
  title: string;
  insertAfter: number;
  pages: {index: number; name: string}[];
  apply: (selection: ReadonlySet<number>, isCurrent: () => boolean) => Promise<void>;
};

type Destination = {scene: EditableProject; index: number; revision: number};
type Options = {
  current: () => Destination;
  show: (request: PageImportRequest) => void;
  commit: (report: EditableProject, index: number, message: string) => void;
  feedback: (message: string) => void;
};

export function pageImportSession({current, show, commit, feedback}: Options) {
  let request = 0;
  return async (input: ProjectFileInput) => {
    const activeRequest = ++request;
    const {scene: target, index: after} = current();
    const destinationMatches = (destination: Destination) => destination.scene === target && destination.index === after;
    const requestIsCurrent = () => activeRequest === request && destinationMatches(current());
    try {
      const source = await readProjectFile(input);
      if (!requestIsCurrent()) return;
      show({
        title: source.title, insertAfter: after + 1,
        pages: source.pages.map((entry, index) => ({index, name: entry.name})),
        async apply(selection, isOpen) {
          const {revision} = current();
          if (!requestIsCurrent()) throw Error('The destination changed. Select the file again.');
          const proposal = importReportPages(target, initializeProject(source), selection, after + 1);
          if (!validScene(proposal) || !validGraphicGraph(proposal.pages, proposal.masters, proposal.graphics)
            || proposal.graphics.some(graphic => ![graphic.width, graphic.height].every(dimension =>
              Number.isInteger(dimension) && dimension >= 72 && dimension <= 2880) || !graphic.items.length))
            throw Error('The selected pages exceed the report limits or contain missing resources.');
          await prepareFonts(proposal.fonts);
          if (!isOpen()) return;
          if (!requestIsCurrent() || current().revision !== revision)
            throw Error('The destination changed. Select the file again.');
          commit(initializeProject(proposal), after + 1, selection.size === 1 ? 'Page imported' : selection.size + ' pages imported');
        }
      });
    } catch (error) {
      if (requestIsCurrent()) feedback(error instanceof Error ? error.message : String(error));
    }
  };
}
