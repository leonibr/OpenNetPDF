import {Component, computed, effect, ElementRef, inject, signal} from '@angular/core';
import {FolioIcon} from './icon';

type Reference = 'selection' | 'page' | 'margins' | 'key';
type Action = 'left' | 'horizontal-center' | 'right' | 'top' | 'vertical-center' | 'bottom' | 'space-horizontal' | 'space-vertical';
type Axis = 'width' | 'height';
type ArrangeObject = {id: string; name: string; locked: boolean; scalable: boolean;
  dimensions: Record<Axis, number> | null};
type ArrangeState = {page: boolean; repeat?: boolean; swapPhotos?: boolean;
  objects: ArrangeObject[]};

@Component({
  selector: 'folio-arrange',
  imports: [FolioIcon],
  templateUrl: './arrange.html',
  host: {'(folio-arrange-state)': 'present($event)', class: 'angular-layout'}
})
export class FolioArrange {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<ArrangeState>({page: false, objects: []});
  private readonly preference = signal<Reference | null>(null);
  private readonly preferredKey = signal('');
  protected readonly keepProportions = signal(false);
  private readonly movable = computed(() => this.state().objects.filter(object => !object.locked));
  protected readonly references = computed(() => {
    const choices: {id: Reference; label: string}[] = [];
    if (this.movable().length >= 2) choices.push({id: 'selection', label: 'Selection'});
    if (this.state().page && this.movable().length) choices.push({id: 'page', label: 'Page'}, {id: 'margins', label: 'Margins'});
    if (this.state().objects.length >= 2 && this.movable().length) choices.push({id: 'key', label: 'Key object'});
    return choices;
  });
  protected readonly reference = computed(() => {
    const choices = this.references(), previous = this.preference();
    return choices.find(choice => choice.id === previous)?.id ?? choices[0]?.id;
  });
  protected readonly key = computed(() => {
    const objects = this.state().objects, previous = this.preferredKey();
    if (objects.some(object => object.id === previous)) return previous;
    return (objects.find(object => object.locked) ?? objects.at(-1))?.id ?? '';
  });
  private readonly eligible = computed(() => this.movable().filter(object => this.reference() !== 'key' || object.id !== this.key()));
  protected readonly canAlign = computed(() => this.eligible().length > 0);
  protected readonly canSpace = computed(() => this.reference() !== 'key' &&
    this.eligible().length >= (this.reference() === 'selection' ? 3 : 2));
  protected readonly matchAxes = computed(() => {
    const key = this.state().objects.find(object => object.id === this.key());
    return (['width', 'height'] as const).filter(axis => key?.dimensions?.[axis]
      && this.eligible().some(object => object.scalable && object.dimensions?.[axis]));
  });

  protected readonly alignment: {id: Action; label: string; icon: string}[] = [
    {id: 'left', label: 'Align left', icon: 'align-start-vertical'},
    {id: 'horizontal-center', label: 'Align horizontal centers', icon: 'align-center-vertical'},
    {id: 'right', label: 'Align right', icon: 'align-end-vertical'},
    {id: 'top', label: 'Align tops', icon: 'align-start-horizontal'},
    {id: 'vertical-center', label: 'Align vertical centers', icon: 'align-center-horizontal'},
    {id: 'bottom', label: 'Align bottoms', icon: 'align-end-horizontal'}
  ];

  constructor() {
    const activeKey = computed(() => this.reference() === 'key' ? this.key() : null);
    effect(() => {
      this.element.dispatchEvent(new CustomEvent('folio-arrange-key', {detail: activeKey()}));
    });
  }

  present(event: Event) {
    this.state.set((event as CustomEvent<ArrangeState>).detail);
  }

  protected chooseReference(event: Event) {
    const value = (event.currentTarget as HTMLSelectElement).value;
    const choice = this.references().find(reference => reference.id === value);
    if (choice) this.preference.set(choice.id);
  }

  protected chooseKey(event: Event) {
    this.preferredKey.set((event.currentTarget as HTMLSelectElement).value);
  }

  protected openRepeat() {
    this.element.dispatchEvent(new Event('folio-arrange-repeat'));
  }

  protected swapPhotos() {
    this.element.dispatchEvent(new Event('folio-swap-photos'));
  }

  protected setMatchProportions(event: Event) {
    this.keepProportions.set((event.currentTarget as HTMLInputElement).checked);
  }

  protected matchSize(axis: Axis) {
    this.element.dispatchEvent(new CustomEvent('folio-match-size', {
      detail: {axis, key: this.key(), proportional: this.keepProportions()}
    }));
  }

  protected arrange(action: Action) {
    this.element.dispatchEvent(new CustomEvent('folio-arrange-command', {
      bubbles: true, detail: {action, reference: this.reference(), key: this.key()}
    }));
  }
}
