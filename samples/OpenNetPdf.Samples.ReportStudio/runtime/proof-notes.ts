import {validPageId} from './navigation.js';
import type {Point, Size} from './scene-model.js';

export type ProofNote = Point & {id: string; text: string; resolved: boolean};
export type NoteDraft = Point & {id?: string; text: string};
export type NoteEdit = {type: 'save'; id?: string; note: NoteDraft} | {type: 'delete' | 'resolve'; id: string};
export type NoteCommand = NoteEdit | {type: 'close'} | {type: 'pick'} | {type: 'cancel-pick'};

export const maxProofNotes = 64;
export const maxProofNoteLength = 1200;

export function validProofNote(value: unknown): value is ProofNote {
  if (!value || typeof value !== 'object') return false;
  const note = value as Partial<Record<keyof ProofNote, unknown>>;
  return validPageId(note.id) && [note.x, note.y].every(value => typeof value === 'number' && Number.isFinite(value) && value >= 0 && value <= 2880)
    && typeof note.text === 'string' && note.text.trim().length > 0 && note.text.length <= maxProofNoteLength
    && !/[\x00-\x08\x0b-\x1f\x7f]/u.test(note.text) && typeof note.resolved === 'boolean';
}

export function validProofNotes(notes: unknown): notes is ProofNote[] | undefined {
  return notes === undefined || (Array.isArray(notes) && notes.length <= maxProofNotes
    && notes.every(validProofNote) && new Set(notes.map(note => note.id)).size === notes.length);
}

export function reviseProofNotes(owner: Size & {proofNotes?: ProofNote[]}, action: NoteEdit) {
  const notes = owner.proofNotes ?? [];
  const index = notes.findIndex(note => note.id === action.id);
  const current = notes[index];
  if (action.type === 'save') {
    const {x, y, text} = action.note;
    const note = {id: current?.id ?? crypto.randomUUID(), x, y, text: text.trim(), resolved: current?.resolved ?? false};
    if (!validProofNote(note) || x > owner.width || y > owner.height)
      throw Error('Enter a note and position it within the trim.');
    if (!current && (action.id || notes.length >= maxProofNotes)) throw Error('The note changed or the page reached its note limit.');
    return current ? notes.map(existing => existing === current ? note : existing) : [...notes, note];
  }
  if (current && action.type === 'resolve')
    return notes.map(existing => existing === current ? {...current, resolved: !current.resolved} : existing);
  if (current && action.type === 'delete') return notes.filter(note => note !== current);
  throw Error('This note is no longer available.');
}
