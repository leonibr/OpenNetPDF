import {walkItems} from './graphics.js';
import type {EditableProject} from './project-state.js';
import {readingRoles, supportsTableReading, validReadingLanguage, validReadingTag, type ReadingRole} from './reading-order.js';
import type {ReadingTag, SceneLayer, ScenePage} from './scene-model.js';

type Location = {report: EditableProject; owner: ScenePage; revision: number};
type Options = {
  current: () => Location | null;
  change: (edit: () => void, message: string) => void;
  show: (request: ReadingOrderRequest) => void;
};
export type ReadingOrderTag = {id: string; role: ReadingRole; alt?: string};
type ReadingLayer = {id: string; name: string; suggestedRole: ReadingRole; table: boolean};
export type ReadingOrderRequest = {
  language: string;
  layers: ReadingLayer[];
  tags: ReadingOrderTag[];
  apply: (language: string, tags: ReadingOrderTag[]) => void;
};

function suggestedRole(item: SceneLayer, table: boolean): ReadingRole {
  if (table) return 'Table';
  if (item.kind === 'paragraph' || item.kind === 'text') return 'P';
  return ['image', 'group', 'graphic', 'chart', 'specimen', 'table'].includes(item.kind) ? 'Figure' : 'Artifact';
}

export function readingOrderEditor(options: Options) {
  return (owner: ScenePage) => {
    const initial = options.current();
    if (!initial || owner !== initial.owner) return;
    const {report, revision} = initial;
    const items = [...walkItems(owner.items)].filter(item => item.reading || item.commands.length
      || item.children?.length || item.graphicId || item.contents);
    const byId = new Map(items.map(item => [item.id, item]));
    const layers = items.map(item => {
      const table = supportsTableReading(item);
      return {id: item.id, name: item.name.replace(/\s+/g, ' ').trim() || item.kind, table, suggestedRole: suggestedRole(item, table)};
    });
    const tags: ReadingOrderTag[] = items.flatMap(({id, reading}) => {
      const role = readingRoles.find(candidate => candidate === reading?.role);
      return reading && role ? [{id, role, alt: reading.alt, order: reading.order}] : [];
    }).sort((a, b) => a.order - b.order).map(({id, role, alt}) => ({id, role, alt}));

    options.show({layers, tags, language: report.readingLanguage ?? 'en', apply(language, updates) {
      const location = options.current();
      if (!location || location.report !== report || location.owner !== owner || location.revision !== revision)
        throw Error('The page changed. Reopen Reading order.');
      if (!validReadingLanguage(language)) throw Error('Enter a document language such as en or en-GB.');
      const roles = new Map<string, ReadingTag>();
      for (const [index, {id, role, alt}] of updates.entries()) {
        const item = byId.get(id);
        if (!item || roles.has(id)) throw Error('Choose each layer on this page at most once.');
        const tag = {role, alt, order: index + 1};
        if (role === 'Table' && !supportsTableReading(item))
          throw Error('Choose a table frame or specimen results for the table role.');
        if (!validReadingTag(tag)) throw Error('Enter a figure description for “' + item.name + '”.');
        roles.set(id, tag);
      }
      options.change(() => {
        report.readingLanguage = language;
        for (const entry of items) {
          const tag = roles.get(entry.id);
          if (tag) entry.reading = tag;
          else delete entry.reading;
        }
      }, 'Reading order updated');
    }});
  };
}
