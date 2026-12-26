import {Component, ElementRef, inject, signal} from '@angular/core';

type Fade = {angle: number; extent: number; layers: number; opacity: number; darkest: 'start' | 'end'};
type FadeState = {id: string; settings: Fade; maxLayers: number};

@Component({
  selector: 'folio-stacked-fade',
  templateUrl: './stacked-fade.html',
  host: {class: 'angular-layout', '(folio-stacked-fade-state)': 'present($event)'}
})
export class FolioStackedFade {
  private readonly host = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<FadeState | null>(null);
  protected readonly error = signal('');

  present(event: Event) {
    const state = (event as CustomEvent<FadeState | null>).detail;
    if (state?.id !== this.state()?.id) this.error.set('');
    this.state.set(state);
  }

  protected number(field: Exclude<keyof Fade, 'darkest'>, input: HTMLInputElement, divisor = 1) {
    const current = this.state();
    if (!current) return;
    if (!input.validity.valid || !Number.isFinite(input.valueAsNumber)) {
      const label = input.labels?.[0]?.textContent?.trim();
      const reason = input.validationMessage || 'Enter a number.';
      input.value = String(current.settings[field] * divisor);
      this.error.set(label ? label + '. ' + reason : reason);
      return;
    }
    this.update({[field]: input.valueAsNumber / divisor});
  }

  protected direction(value: string) {
    if (value === 'start' || value === 'end') this.update({darkest: value});
  }

  private update(changes: Partial<Fade>) {
    const current = this.state();
    if (!current) return;
    this.error.set('');
    this.host.dispatchEvent(new CustomEvent('folio-stacked-fade-edit', {detail: {id: current.id, changes}}));
  }
}
