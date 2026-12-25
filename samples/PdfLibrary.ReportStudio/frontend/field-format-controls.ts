import {Component, input, output} from '@angular/core';

export type FormatKind = 'raw' | 'decimal' | 'currency' | 'percent' | 'date';
export type FormatOptions = {kind: FormatKind; locale: string; decimals: number; currency: string; style: 'short' | 'long'};
export type Format = {kind: 'decimal' | 'percent'; locale: string; decimals: number}
  | {kind: 'currency'; locale: string; decimals: number; currency: string}
  | {kind: 'date'; locale: string; style: 'short' | 'long'};

export const defaultFormat: FormatOptions = {kind: 'raw', locale: 'en-US', decimals: 2, currency: 'USD', style: 'long'};

export function formatConfig({kind, locale, decimals, currency, style}: FormatOptions): Format | undefined {
  switch (kind) {
    case 'date': return {kind, locale, style};
    case 'currency': return {kind, locale, decimals, currency};
    case 'decimal':
    case 'percent': return {kind, locale, decimals};
    default: return undefined;
  }
}

export function formatOptionsIssue(format?: Format) {
  return format && 'decimals' in format && (!Number.isInteger(format.decimals) || format.decimals < 0 || format.decimals > 6)
    ? 'Choose 0 to 6 decimal places.' : '';
}

@Component({
  selector: 'folio-field-format-controls',
  templateUrl: './field-format-controls.html',
  host: {class: 'angular-layout'}
})
export class FolioFieldFormatControls {
  readonly format = input.required<FormatOptions>();
  readonly allowDate = input(true);
  readonly locales = input.required<readonly string[]>();
  readonly currencies = input.required<readonly string[]>();
  readonly edited = output<Partial<FormatOptions>>();

  protected changeFormat(key: keyof FormatOptions, event: Event) {
    const input = event.currentTarget as HTMLInputElement;
    this.edited.emit({[key]: key === 'decimals' ? input.valueAsNumber : input.value});
  }
}
