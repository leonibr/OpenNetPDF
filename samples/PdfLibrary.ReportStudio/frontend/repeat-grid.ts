import {ChangeDetectorRef, Component, ElementRef, inject, signal, viewChild} from '@angular/core';
import {FolioIcon} from './icon';

import type {RepeatGrid as Grid} from '../frontend-runtime/repeat-grid';
import type {RepeatGridConnection as Connection} from '../frontend-runtime/repeat-grid-session';

type Unit = keyof Connection['units'];
type Preview = ReturnType<Connection['preview']>;

@Component({
  selector: 'folio-repeat-grid',
  imports: [FolioIcon],
  templateUrl: './repeat-grid.html',
  host: {class: 'angular-layout', '(folio-repeat-grid-open)': 'open($event)'}
})
export class FolioRepeatGrid {
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly changeDetector = inject(ChangeDetectorRef);
  private connection: Connection | null = null;
  protected readonly grid = signal<Grid>({columns: 2, rows: 2, horizontal: 12, vertical: 12});
  protected readonly unit = signal<Unit>('pt');
  protected readonly result = signal<Preview>({count: 0, outside: false});
  protected readonly busy = signal(false);
  protected readonly units: {id: Unit; label: string}[] = [
    {id: 'pt', label: 'Points'}, {id: 'in', label: 'Inches'}, {id: 'cm', label: 'Centimeters'},
    {id: 'mm', label: 'Millimeters'}, {id: 'px', label: 'Pixels'}
  ];
  protected readonly maxCells = signal(100);

  open(event: Event) {
    const dialog = this.dialog().nativeElement;
    if (dialog.open) return;
    this.connection = (event as CustomEvent<Connection>).detail;
    this.unit.set('pt');
    this.maxCells.set(this.connection.maxCells);
    this.grid.set({columns: 2, rows: 2, horizontal: 12, vertical: 12});
    this.publish();
    this.changeDetector.detectChanges();
    dialog.showModal();
  }

  protected displayGap(value: number) {
    if (!Number.isFinite(value)) return '';
    return Number((value / (this.connection?.units[this.unit()] ?? 1)).toFixed(4));
  }

  protected chooseUnit(value: string) {
    const unit = this.units.find(option => option.id === value);
    if (unit) this.unit.set(unit.id);
  }

  protected change(key: keyof Grid, value: number) {
    const points = key === 'horizontal' || key === 'vertical' ? this.connection?.units[this.unit()] ?? 1 : 1;
    this.grid.update(current => ({...current, [key]: value * points}));
    this.publish();
  }

  private publish() {
    if (this.connection) this.result.set(this.connection.preview(this.grid()));
  }

  protected async apply() {
    if (this.busy() || this.result().issue || !this.connection) return;
    this.busy.set(true);
    try {
      if (await this.connection.apply(this.grid())) this.close();
      else this.result.update(result => ({...result, issue: 'The copies could not be added.'}));
    } catch (error) {
      this.result.update(result => ({...result, issue: error instanceof Error ? error.message : String(error)}));
    } finally {
      this.busy.set(false);
    }
  }

  protected cancel(event: Event) {
    if (this.busy()) event.preventDefault();
  }

  protected close() { this.dialog().nativeElement.close(); }

  protected closed() {
    this.connection?.close();
    this.connection = null;
  }
}
