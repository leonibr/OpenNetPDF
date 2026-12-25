import {validPaintColor} from './paint-colors.js';

export const templateKeyPattern = /^[a-zA-Z][a-zA-Z0-9_]{0,63}$/;
export const maxTemplateColorInputs = 32;

export function validTemplateColorInputs(inputs: unknown): inputs is Readonly<Record<string, string>> | undefined {
  if (inputs === undefined) return true;
  if (!inputs || typeof inputs !== 'object' || Array.isArray(inputs)) return false;
  const entries = Object.entries(inputs);
  return entries.length <= maxTemplateColorInputs
    && new Set(Object.values(inputs)).size === entries.length
    && entries.every(([source, key]) => validPaintColor(source) && typeof key === 'string' && templateKeyPattern.test(key));
}
