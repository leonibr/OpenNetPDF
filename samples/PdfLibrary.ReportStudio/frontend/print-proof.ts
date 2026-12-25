import {afterNextRender, Component, ElementRef, inject, Injector, signal, viewChild} from '@angular/core';
import {FolioIcon} from './icon';
import {FolioProofFind} from './proof-find';
import {FolioProofGuides} from './proof-guides';
import {FolioProofPages, FolioProofPager} from './proof-navigation';
import {FolioProofNotes} from './proof-notes';
import {FolioProofReading} from './proof-reading';

import type {ProofAction, ProofCommand, ProofFocus, ProofView} from '../frontend-runtime/proof-model';

@Component({
  selector: 'folio-print-proof',
  imports: [FolioIcon, FolioProofFind, FolioProofGuides, FolioProofPages, FolioProofPager, FolioProofNotes, FolioProofReading],
  host: {
    class: 'angular-layout',
    '(folio-print-proof-state)': 'present($event)',
    '(folio-print-proof-focus)': 'focus($event)'
  },
  templateUrl: './print-proof.html'
})
export class FolioPrintProof {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly injector = inject(Injector);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly issues = viewChild.required<ElementRef<HTMLDetailsElement>>('issues');
  protected readonly state = signal<ProofView | null>(null);

  protected present(event: Event) {
    const next = (event as CustomEvent<ProofView | null>).detail;
    if (!this.state() || !next) this.issues().nativeElement.open = false;
    this.state.set(next);
  }

  protected focus(event: Event) {
    const focus = (event as CustomEvent<ProofFocus>).detail;
    afterNextRender(() => {
      if (this.dialog().nativeElement.open)
        this.host.querySelector<HTMLElement>('#proof-' + focus)?.focus({preventScroll: true});
    }, {injector: this.injector});
  }

  protected run(action: ProofAction) {
    this.send({action});
  }

  protected box(value: string) {
    if (value === '0' || value === '1' || value === '2') this.send({action: 'box', value});
  }

  protected zoom(value: string) {
    if (value === 'fit' || value === '100' || value === '150') this.send({action: 'zoom', value});
  }

  private send(detail: ProofCommand) {
    this.host.dispatchEvent(new CustomEvent('folio-print-proof-command', {detail}));
  }
}
