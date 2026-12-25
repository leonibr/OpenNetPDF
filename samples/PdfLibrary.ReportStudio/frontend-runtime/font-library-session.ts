import {activateFonts, builtInCount, fontChoices, prepareFonts, readImportedFont} from './fonts.js';
import type {EditableProject} from './project-state.js';

type FontChoice = {id: string; name: string; builtIn: boolean};
export type FontLibraryRequest = {
  choices: () => FontChoice[];
  importFile: (file: File) => Promise<string>;
};
type Options = {
  current: () => EditableProject | undefined;
  change: (apply: () => void, message: string) => void;
  show: (request: FontLibraryRequest) => void;
};

export function fontLibrarySession(options: Options) {
  return () => {
    const report = options.current();
    if (!report) return;
    function requireCurrent() {
      if (report !== options.current()) throw Error('The project changed. Reopen Document fonts before importing.');
    }
    options.show({
      choices: () => report === options.current()
        ? fontChoices().map(([id, name]) => ({id, name, builtIn: Number(id) < builtInCount})) : [],
      async importFile(file) {
        requireCurrent();
        const previous = report.fonts;
        const validateDestination = () => {
          requireCurrent();
          if (previous !== report.fonts) throw Error('The project fonts changed. Import the font again.');
        };
        const font = await readImportedFont(file, previous.length);
        validateDestination();
        const next = [...previous, font];
        await prepareFonts(next);
        validateDestination();
        options.change(() => {
          report.fonts = next;
          activateFonts(next);
        }, 'Font imported');
        return font.name;
      }
    });
  };
}
