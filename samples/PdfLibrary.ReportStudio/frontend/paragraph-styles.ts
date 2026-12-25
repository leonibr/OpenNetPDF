import {afterNextRender, Component, computed, ElementRef, inject, Injector, signal, viewChild} from '@angular/core';
import {
  maxCharacterWidth, maxParagraphIndent, maxParagraphSpacing, maxParagraphStyles, minCharacterWidth,
  paragraphAlignments, paragraphAppearance, type ParagraphAppearance, type ParagraphStyle
} from '../frontend-runtime/paragraph-styles';
import {FolioIcon} from './icon';

import type {StyleLibrary as Library, StyleLibraryRequest as LibraryRequest, StyleProperty} from '../frontend-runtime/paragraph-style-session';

type NumberProperty = Exclude<keyof ParagraphAppearance, 'font' | 'alignment' | 'color'>;

const measurements: {property: NumberProperty; label: string; min: number; max: number}[] = [
  {property: 'size', label: 'Style Size (pt)', min: 1, max: 500},
  {property: 'leading', label: 'Style Leading (pt)', min: 1, max: 600},
  {property: 'spaceAfter', label: 'Style Space after paragraph (pt)', min: 0, max: maxParagraphSpacing},
  {property: 'characterWidth', label: 'Style Character width (%)', min: minCharacterWidth, max: maxCharacterWidth},
  {property: 'firstLineIndent', label: 'Style First-line indent (pt)', min: 0, max: maxParagraphIndent},
  {property: 'hangingIndent', label: 'Style Hanging indent (pt)', min: 0, max: maxParagraphIndent}
];

@Component({
  selector: 'folio-paragraph-styles',
  imports: [FolioIcon],
  host: {class: 'angular-layout', '(folio-paragraph-styles-open)': 'open($event)'},
  templateUrl: './paragraph-styles.html'
})
export class FolioParagraphStyles {
  private readonly injector = inject(Injector);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly name = viewChild<ElementRef<HTMLInputElement>>('styleName');
  private request: LibraryRequest | null = null;
  private readonly selection = signal<string | null>(null);
  protected readonly library = signal<Library>({styles: [], fonts: []});
  protected readonly active = computed(() => this.library().styles.find(style => style.id === this.selection()));
  protected readonly status = signal('');
  protected readonly limits = maxParagraphStyles;
  protected readonly alignments = paragraphAlignments;
  protected readonly measurements = measurements;
  protected readonly appearance = computed(() => {
    const active = this.active();
    return active ? paragraphAppearance(active) : null;
  });
  protected readonly preview = computed(() => {
    const style = this.appearance();
    if (!style) return null;
    const brightness = ((style.color >> 16) & 255) * .2126 +
      ((style.color >> 8) & 255) * .7152 + (style.color & 255) * .0722;
    return {
      color: '#' + style.color.toString(16).padStart(6, '0'),
      background: brightness > 150 ? '#192940' : '#f6f8fc',
      size: Math.min(style.size, 42),
      lineHeight: Math.min(3, Math.max(1, style.leading / style.size)),
      transform: `scaleX(${style.characterWidth / 100})`,
      origin: (style.alignment === 'justify' ? 'left' : style.alignment) + ' center',
      indent: style.firstLineIndent - style.hangingIndent
    };
  });

  protected open(event: Event) {
    const request = (event as CustomEvent<LibraryRequest>).detail;
    this.request = request;
    this.refresh(request.id);
    const dialog = this.dialog().nativeElement;
    if (!dialog.open) dialog.showModal();
    if (request.focusName) this.focusName();
  }

  protected close() {
    if (!this.dialog().nativeElement.open) this.request = null;
  }

  protected choose(id: string) {
    this.refresh(id);
  }

  protected add() {
    const id = this.request?.create();
    if (!id) return;
    this.refresh(id);
    this.focusName();
  }

  protected remove() {
    const active = this.active();
    if (!active) return;
    const issue = this.request?.remove(active.id);
    this.refresh(issue ? active.id : null);
    if (issue) this.status.set(issue);
  }

  protected rename(control: HTMLInputElement) {
    const current = this.active();
    if (!current) return;
    const name = control.value.trim().slice(0, 60);
    if (!name || this.library().styles.some(style => style.id !== current.id && style.name.toLowerCase() === name.toLowerCase())) {
      this.status.set('Enter a unique style name.');
      control.value = current.name;
      return;
    }
    control.value = name;
    this.edit('name', name);
  }

  protected setMeasurement(control: HTMLInputElement, property: NumberProperty, min: number, max: number) {
    const style = this.appearance();
    if (!style) return;
    const candidate = control.valueAsNumber;
    const value = Number.isFinite(candidate) ? Number(Math.max(min, Math.min(max, candidate)).toFixed(6)) : style[property];
    control.value = String(value);
    this.edit(property, value);
  }

  protected setFont(value: string) {
    if (this.library().fonts.some(([id]) => id === value)) this.edit('font', Number(value));
  }

  protected setAlignment(value: string) {
    const alignment = paragraphAlignments.find(([id]) => id === value);
    if (alignment) this.edit('alignment', alignment[0]);
  }

  protected setColor(value: string) {
    this.edit('color', Number.parseInt(value.slice(1), 16));
  }

  private edit<K extends StyleProperty>(property: K, value: ParagraphStyle[K]) {
    const style = this.active();
    if (!style) return;
    const issue = this.request?.edit(style.id, property, value);
    this.refresh(style.id);
    if (issue) this.status.set(issue);
  }

  private refresh(id: string | null) {
    if (!this.request) return;
    const library = this.request.read();
    const current = library.styles.find(style => style.id === id) ?? library.styles[0];
    this.library.set(library);
    this.selection.set(current?.id ?? null);
    this.request.select(current?.id ?? null);
    const count = current ? this.request.usage(current.id) : 0;
    this.status.set(current ? count + (count === 1 ? ' paragraph uses this style.' : ' paragraphs use this style.') : '');
  }

  private focusName() {
    const selection = this.selection();
    afterNextRender(() => {
      if (!this.dialog().nativeElement.open || this.selection() !== selection) return;
      const input = this.name()?.nativeElement;
      input?.focus();
      input?.select();
    }, {injector: this.injector});
  }
}
