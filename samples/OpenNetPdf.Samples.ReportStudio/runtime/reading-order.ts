import type {PhotoCommand} from './photo-model.js';
import type {ReadingTag, SceneLayer, TableReadingCell} from './scene-model.js';

export const readingRoles = ['P', 'H1', 'H2', 'H3', 'Caption', 'Figure', 'Table', 'Artifact'] as const;
export type ReadingRole = typeof readingRoles[number];

export function supportsTableReading(item?: SceneLayer | null) {
  return Boolean(item?.tableFrame || item?.specimenResults);
}

export function cellReading(commands: readonly PhotoCommand[], first: number, properties?: Omit<TableReadingCell, 'commands'>): TableReadingCell {
  const text = [];
  for (let index = first; index < commands.length; index++)
    if (commands[index].op === 'text' && commands[index].text) text.push(index);
  return {commands: text, ...properties};
}

export function validReadingLanguage(language: unknown) {
  return language === undefined || (typeof language === 'string' && language.length <= 63
    && /^[a-z0-9]{1,8}(?:-[a-z0-9]{1,8})*$/i.test(language));
}

export function validReadingTag(value: unknown): value is ReadingTag {
  if (!value || typeof value !== 'object') return false;
  const tag = value as Partial<Record<keyof ReadingTag, unknown>>;
  return typeof tag.order === 'number' && Number.isInteger(tag.order) && tag.order >= 1 && tag.order <= 4096
    && readingRoles.some(role => role === tag.role)
    && (tag.role === 'Figure' ? typeof tag.alt === 'string' && !!tag.alt.trim() && tag.alt.length <= 500 : tag.alt == null);
}
