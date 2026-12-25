import {afterNextRender, Component, ElementRef, inject, Injector, signal, viewChild} from '@angular/core';
import type {GuideInspectorCommand, GuideInspectorState} from '../frontend-runtime/guide-inspector';

@Component({
  selector: 'folio-guide-inspector',
  templateUrl: './guide-inspector.html',
  host: {'(folio-guide-inspector-state)': 'present($event)'}
})
export class FolioGuideInspector {
  private readonly injector = inject(Injector);
  private readonly position = viewChild<ElementRef<HTMLInputElement>>('position');
  private readonly summary = viewChild<ElementRef<HTMLElement>>('summary');
  private ownerId: string | undefined;
  protected readonly state = signal<GuideInspectorState | null>(null);
  protected readonly expanded = signal(false);
  protected readonly error = signal('');

  protected present(event: Event) {
    const next = (event as CustomEvent<GuideInspectorState | null>).detail;
    const previous = this.state();
    if (next && next.ownerId !== this.ownerId) {
      this.ownerId = next.ownerId;
      this.expanded.set(false);
    }
    if (previous?.guide?.id !== next?.guide?.id || previous?.unit !== next?.unit) this.error.set('');
    this.state.set(next);
  }

  protected toggle(details: HTMLDetailsElement) {
    if (details.isConnected) this.expanded.set(details.open);
  }

  protected setPosition(input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber)) this.edit({type: 'position', value: input.valueAsNumber});
    const guide = this.state()?.guide;
    if (guide && input.isConnected) input.value = String(guide.value);
  }

  protected edit(command: GuideInspectorCommand) {
    const current = this.state();
    if (!current) return;
    this.error.set(current.edit(command) ?? '');
    const updated = this.state();
    if (!updated || updated === current || updated.ownerId !== current.ownerId || command.type === 'position') return;
    const id = updated.guide?.id;
    afterNextRender(() => {
      const next = this.state();
      if (!next || next.ownerId !== updated.ownerId || next.guide?.id !== id) return;
      if (id) this.position()?.nativeElement.focus();
      else this.summary()?.nativeElement.focus();
    }, {injector: this.injector});
  }
}
